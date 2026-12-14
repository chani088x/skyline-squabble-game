using System;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using UnityEngine;

namespace SkylineSquabble.Networking
{
    /// <summary>Starts and stops Netcode sessions and enforces who may join.</summary>
    public sealed class SessionLauncher : MonoBehaviour
    {
        const int ConnectTimeoutMilliseconds = 1000;
        const int MaxConnectAttempts = 8;
        const ushort LoopbackPortMin = 50000;
        const ushort LoopbackPortMax = 60000;
        const int LoopbackPortAttempts = 12;

        public NetworkManager Network;
        public UnityTransport Transport;
        public GameObject SessionPrefab;

        SessionMode _mode;
        int _soloPlayers = 2;
        int _quickMatchPlayers;
        bool _soloItemRule;
        ushort _protocolVersion = NetProtocol.Version;
        NetSession _hosted;
        ushort[] _portsForTesting;

        /// <summary>The devices in the hosted match (story 090): one seat per machine.</summary>
        readonly MatchDevices _devices = new MatchDevices();

        /// <summary>The protocol version this machine presents and announces.</summary>
        public ushort ProtocolVersion => _protocolVersion;

        /// <summary>The map this machine's world is built for (story 080): a client names it when joining, a host lets in only the same.</summary>
        public int MapIndex { get; set; }

        /// <summary>How many ports the last single-player start had to try.</summary>
        public int LastLoopbackAttempts { get; private set; }

#if AUTOTEST
        /// <summary>Makes the next single-player start try these ports first, to exercise the retry. Test builds only (SEC-010).</summary>
        public void SetLoopbackPortsForTesting(params ushort[] ports)
        {
            _portsForTesting = ports;
        }
#endif

        /// <summary>Raised on a client when its connection ended or was refused. The argument is the reason.</summary>
        public event Action<string> LocalConnectionLost;

        /// <summary>Raised on the host when a player arrives.</summary>
        public event Action<ulong> RemoteConnected;

        /// <summary>Raised on the host when a player leaves.</summary>
        public event Action<ulong> RemoteDisconnected;

        /// <summary>True while a previous session is still shutting down or running.</summary>
        public bool IsBusy => Network.ShutdownInProgress || Network.IsListening;

        void Awake()
        {
            // Netcode keeps its manager alive across scene changes, so every scene shares the first one
            // made, and each scene's launcher lends it that scene's session prefab while it is loaded.
            if (Network == null)
            {
                Network = NetworkManager.Singleton != null ? NetworkManager.Singleton : CreateNetwork();
                Transport = Network.GetComponent<UnityTransport>();
            }

            if (!Network.NetworkConfig.Prefabs.Contains(SessionPrefab))
            {
                Network.AddNetworkPrefab(SessionPrefab);
            }

            Network.ConnectionApprovalCallback = OnConnectionApproval;
            Network.OnClientConnectedCallback += OnClientConnected;
            Network.OnClientDisconnectCallback += OnClientDisconnected;
        }

        void OnDestroy()
        {
            if (Network != null)
            {
                Network.ConnectionApprovalCallback = null;
                Network.OnClientConnectedCallback -= OnClientConnected;
                Network.OnClientDisconnectCallback -= OnClientDisconnected;

                // Both players must hold the same prefab list to connect, so a scene takes its prefab with it.
                if (!Network.IsListening && Network.NetworkConfig.Prefabs.Contains(SessionPrefab))
                {
                    Network.RemoveNetworkPrefab(SessionPrefab);
                }
            }
        }

        static NetworkManager CreateNetwork()
        {
            var host = new GameObject("NetworkManager");
            var transport = host.AddComponent<UnityTransport>();
            var network = host.AddComponent<NetworkManager>();
            network.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                EnableSceneManagement = false,
                ConnectionApproval = true,
                TickRate = 30,
                ClientConnectionBufferTimeout = 15
            };
            return network;
        }

#if AUTOTEST
        /// <summary>Overrides the protocol version this client presents. Used to exercise rejection. Test builds only (SEC-010).</summary>
        public void SetProtocolVersionForTesting(ushort version)
        {
            _protocolVersion = version;
        }
#endif

        /// <summary>
        /// Starts a loopback-only host for a game against the AI. The port is arbitrary, and the system
        /// may have reserved or be using the one picked, so several are tried before giving up.
        /// </summary>
        public bool StartSingle(int players = 2, bool itemRule = false)
        {
            _mode = SessionMode.Single;
            _quickMatchPlayers = 0;
            _soloPlayers = players;
            _soloItemRule = itemRule;
            for (int attempt = 0; attempt < LoopbackPortAttempts; attempt++)
            {
                LastLoopbackAttempts = attempt + 1;
                ushort port = _portsForTesting != null && attempt < _portsForTesting.Length
                    ? _portsForTesting[attempt]
                    : (ushort)UnityEngine.Random.Range(LoopbackPortMin, LoopbackPortMax);
                Transport.SetConnectionData("127.0.0.1", port, "127.0.0.1");
                if (StartHostAndSpawn())
                {
                    _portsForTesting = null;
                    return true;
                }

                if (IsBusy)
                {
                    break;
                }
            }

            _portsForTesting = null;
            return false;
        }

        /// <summary>Starts a host whose room takes up to three more players.</summary>
        public bool StartOnlineHost(ushort port)
        {
            _mode = SessionMode.Online;
            _quickMatchPlayers = 0;
            Transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            return StartHostAndSpawn();
        }

        /// <summary>
        /// Starts the host of a random match through Unity Relay (story 088): this machine was chosen because it
        /// hosts best, and the match begins by itself once <paramref name="players"/> are in.
        /// </summary>
        public bool StartRelayHost(RelayServerData relay, int players)
        {
            _mode = SessionMode.Online;
            _quickMatchPlayers = players;
            Transport.SetRelayServerData(relay);
            return StartHostAndSpawn();
        }

        /// <summary>
        /// Connects to a random match's or a room's host through Unity Relay (story 088), as the player at
        /// <paramref name="place"/> in the room's seat order (story 113, <see cref="RoomPlan.SeatRankOf"/>; -1 for none).
        /// </summary>
        public bool StartRelayClient(RelayServerData relay, int place)
        {
            _mode = SessionMode.Online;
            _quickMatchPlayers = 0;
            Transport.ConnectTimeoutMS = ConnectTimeoutMilliseconds;
            Transport.MaxConnectAttempts = MaxConnectAttempts;
            Transport.SetRelayServerData(relay);
            byte sent = place >= 0 && place < NetProtocol.NoPlace ? (byte)place : NetProtocol.NoPlace;
            Network.NetworkConfig.ConnectionData = NetProtocol.CreatePayload(_protocolVersion, (byte)MapIndex, DeviceKey.ThisDevice, sent);
            return Network.StartClient();
        }

        /// <summary>Connects to a host by address.</summary>
        public bool StartClient(string address, ushort port)
        {
            _mode = SessionMode.Online;
            _quickMatchPlayers = 0;
            Transport.ConnectTimeoutMS = ConnectTimeoutMilliseconds;
            Transport.MaxConnectAttempts = MaxConnectAttempts;
            Transport.SetConnectionData(address, port);
            Network.NetworkConfig.ConnectionData = NetProtocol.CreatePayload(_protocolVersion, (byte)MapIndex, DeviceKey.ThisDevice);
            return Network.StartClient();
        }

        /// <summary>Ends the current session, if any.</summary>
        public void Stop()
        {
            if (Network.IsListening)
            {
                Network.Shutdown();
            }
        }

        bool StartHostAndSpawn()
        {
            _hosted = null;
            _devices.Clear();
            _devices.Host = DeviceKey.ThisDevice;
            Network.NetworkConfig.ConnectionData = NetProtocol.CreatePayload(_protocolVersion, (byte)MapIndex, DeviceKey.ThisDevice);
            if (!Network.StartHost())
            {
                return false;
            }

            GameObject instance = Instantiate(SessionPrefab);
            _hosted = instance.GetComponent<NetSession>();
            _hosted.Mode = _mode;
            _hosted.SoloPlayers = _soloPlayers;
            _hosted.SoloItemRule = _soloItemRule;
            _hosted.QuickMatchPlayers = _quickMatchPlayers;
            instance.GetComponent<NetworkObject>().Spawn();
            return true;
        }

        void OnConnectionApproval(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.CreatePlayerObject = false;
            if (request.ClientNetworkId == Network.LocalClientId)
            {
                response.Approved = true;
                return;
            }

            if (!NetProtocol.IsCompatible(request.Payload))
            {
                response.Approved = false;
                response.Reason = NetProtocol.RejectVersion;
                return;
            }

            if (NetProtocol.MapOf(request.Payload) != MapIndex)
            {
                response.Approved = false;
                response.Reason = NetProtocol.RejectMap;
                return;
            }

            // One seat per machine (story 090): a device already in the match, the host's own included, is refused.
            if (_mode == SessionMode.Single || !_devices.TryAdmit(request.ClientNetworkId, NetProtocol.DeviceKeyOf(request.Payload)))
            {
                response.Approved = false;
                response.Reason = _mode == SessionMode.Single ? NetProtocol.RejectFull : NetProtocol.RejectSameDevice;
                return;
            }

            // The room gives the seat (SEC-009): none against the AI, none while a game is being
            // played, none past the room's size. The seat is held from here, so it is the joining
            // player's when the room is first sent to them.
            if (_hosted == null || Network.ConnectedClientsIds.Count >= NetProtocol.MaxPlayers
                || !_hosted.TryReserveSeat(request.ClientNetworkId, NetProtocol.PlaceOf(request.Payload)))
            {
                _devices.Release(request.ClientNetworkId);
                response.Approved = false;
                response.Reason = NetProtocol.RejectFull;
                return;
            }

            response.Approved = true;
        }

        void OnClientConnected(ulong clientId)
        {
            if (Network.IsServer && clientId != Network.LocalClientId)
            {
                RemoteConnected?.Invoke(clientId);
            }
        }

        void OnClientDisconnected(ulong clientId)
        {
            if (Network.IsServer)
            {
                if (clientId != Network.LocalClientId)
                {
                    // The seat is free again (SEC-009): whoever took it and left does not keep it, nor its device.
                    _devices.Release(clientId);
                    _hosted?.OnRemoteLeft(clientId);
                    RemoteDisconnected?.Invoke(clientId);
                }

                return;
            }

            LocalConnectionLost?.Invoke(Network.DisconnectReason);
        }
    }
}

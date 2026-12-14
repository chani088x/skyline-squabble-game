using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Films one monster from the front into a Render Texture, for the customise window. It only
    /// renders while that window is open.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class PreviewCamera : MonoBehaviour
    {
        const int Pixels = 768;
        // For a monster of scale one; both grow with the monster. Far enough back, and aimed high
        // enough, that the hop of a victory dance and the tallest hat stay in the picture.
        const float DistancePerScale = 10f;
        const float FocusHeightPerScale = 3.15f;
        const float CameraRisePerScale = 0.8f;
        const float ClosestPerScale = 3f;

        // On the home screen's podium (story 049), for a monster of scale one: a little further back,
        // aimed lower and from higher up, so the podium's top shows and all of it fits under the monster.
        // The home stage (story 050) stands the main camera in the same place, so they are shared.
        public const float CutoutDistancePerScale = 13f;
        public const float CutoutFocusPerScale = 1.2f;
        public const float CutoutRisePerScale = 3.3f;

        /// <summary>The widest the lens opens when a building forces the camera in close.</summary>
        const float MaxFieldOfView = 80f;

        static readonly float[] SideAngles = { 0f, 25f, -25f, 45f, -45f, 70f, -70f, 90f, -90f, 135f, -135f, 180f };

        public MonsterView Target;

        /// <summary>
        /// The layer the filmed monster is lent while the home screen cuts it out (story 049). No
        /// other camera draws it, and nothing else is put on it.
        /// </summary>
        public const int StageLayer = 30;

        /// <summary>
        /// The layer of the podium the monster stands on while cut out (story 049). The other cameras
        /// leave it out, so the podium never shows in the city.
        /// </summary>
        public const int PodiumLayer = 29;

        /// <summary>
        /// The pinks the podium's body and foot are painted in (<c>tools/blender/podium.py</c>); they
        /// turn to <see cref="PodiumColour"/>. The body's is Mungchi's deep pink.
        /// </summary>
        public static readonly Color32 PodiumBodyPaint = new Color32(0xE8, 0x70, 0x9F, 0xFF);
        public static readonly Color32 PodiumFootPaint = new Color32(0xB9, 0x50, 0x7E, 0xFF);

        static readonly int BodyHueId = Shader.PropertyToID("_BodyHue");

        /// <summary>The podium, modelled in Blender; shown under the monster only while it is cut out.</summary>
        public Renderer Podium;

        Camera _camera;
        MaterialPropertyBlock _podiumPaint;
        Color _podiumColour = PodiumBodyPaint;
        RenderTexture _texture;
        RenderTexture _stageTexture;
        Camera _stageCamera;
        Vector3 _stageFeet;

        /// <summary>The widest picture of the whole screen made for the home stage; a larger screen gets it scaled up.</summary>
        const int StagePixelsWide = 1920;
        float _baseFieldOfView;
        CameraClearFlags _baseClear;
        Color _baseBackground;
        int _baseMask;
        bool _baseHdr;
        bool _cutout;
        readonly System.Collections.Generic.Dictionary<Renderer, int> _lentLayers = new System.Collections.Generic.Dictionary<Renderer, int>();
        readonly System.Collections.Generic.List<Renderer> _renderers = new System.Collections.Generic.List<Renderer>();

        /// <summary>
        /// While true the picture holds the monster alone on a transparent ground, for the podium on
        /// the home screen (story 049); while false it shows the monster where it stands in the city.
        /// </summary>
        public bool Cutout
        {
            get => _cutout;
            set
            {
                if (_cutout == value || _camera == null)
                {
                    return;
                }

                _cutout = value;
                if (_cutout)
                {
                    _camera.clearFlags = CameraClearFlags.SolidColor;
                    _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                    _camera.cullingMask = (1 << StageLayer) | (1 << PodiumLayer);

                    // An HDR target has no alpha, and the cut-out needs one.
                    _camera.allowHDR = false;
                }
                else
                {
                    _camera.clearFlags = _baseClear;
                    _camera.backgroundColor = _baseBackground;
                    _camera.cullingMask = _baseMask;
                    _camera.allowHDR = _baseHdr;
                    ReturnLayers();
                }

                ShowPodium(_cutout && _camera.enabled);
            }
        }

        /// <summary>
        /// The colour the podium's body takes: the chosen monster's (story 049). Its foot takes a darker
        /// tone of it; the top and the stars keep theirs.
        /// </summary>
        public Color PodiumColour
        {
            get => _podiumColour;
            set
            {
                _podiumColour = value;
                PaintPodium();
            }
        }

        /// <summary>True while the podium is out under the monster. For tests.</summary>
        public bool PodiumShowing => Podium != null && Podium.gameObject.activeSelf;

        void PaintPodium()
        {
            if (Podium == null)
            {
                return;
            }

            _podiumPaint ??= new MaterialPropertyBlock();
            Podium.GetPropertyBlock(_podiumPaint);
            _podiumPaint.SetVector(BodyHueId, SkylineSquabble.Gameplay.PlayerColors.BodyHueFor(_podiumColour, PodiumBodyPaint));
            Podium.SetPropertyBlock(_podiumPaint);
        }

        void ShowPodium(bool show)
        {
            if (Podium != null && Podium.gameObject.activeSelf != show)
            {
                Podium.gameObject.SetActive(show);
            }
        }

        /// <summary>Stands the podium under the monster's feet, turned with it and as big as it is.</summary>
        void PlacePodium(float scale)
        {
            if (Podium == null)
            {
                return;
            }

            Transform podium = Podium.transform;
            podium.SetPositionAndRotation(Target.transform.position, Quaternion.Euler(0f, Target.transform.eulerAngles.y, 0f));
            podium.localScale = new Vector3(scale, scale, scale);
        }

        /// <summary>The camera filming the preview. For tests.</summary>
        public Camera Lens => _camera;

        /// <summary>
        /// The lens the cut-out was framed with on the home screen's podium (story 049); the home stage's
        /// camera is set from it (<see cref="HomeStage.CameraPose"/>).
        /// </summary>
        public float PictureFieldOfView => _baseFieldOfView;

        /// <summary>
        /// The picture of the whole screen the monster and its podium are filmed into for the home stage
        /// (story 053), the screen's shape; made again when the screen changes size.
        /// </summary>
        public RenderTexture StageTexture
        {
            get
            {
                int wide = Mathf.Max(1, Screen.width);
                int high = Mathf.Max(1, Screen.height);
                if (wide > StagePixelsWide)
                {
                    high = Mathf.Max(1, Mathf.RoundToInt(high * (float)StagePixelsWide / wide));
                    wide = StagePixelsWide;
                }

                if (_stageTexture == null || _stageTexture.width != wide || _stageTexture.height != high)
                {
                    RenderTexture old = _stageTexture;
                    // A whole screen's worth: smoothed twice, and on a phone's tiled GPU the extra samples
                    // are never stored, only the picture they resolve to.
                    _stageTexture = new RenderTexture(wide, high, 24, RenderTextureFormat.ARGB32)
                    {
                        name = "MonsterStage",
                        antiAliasing = 2,
                        memorylessMode = RenderTextureMemoryless.MSAA
                    };

                    if (_camera != null && _camera.targetTexture == old && old != null)
                    {
                        _camera.targetTexture = _stageTexture;
                        _camera.ResetAspect();
                    }

                    if (old != null)
                    {
                        old.Release();
                        Destroy(old);
                    }
                }

                return _stageTexture;
            }
        }

        /// <summary>True while the cut-out is filmed as the home stage's camera sees it. For tests.</summary>
        public bool FilmingStage => _stageCamera != null;

        /// <summary>
        /// Story 053: while <paramref name="stageCamera"/> is given, the cut-out is filmed from where that
        /// camera stands against the home stage, whose podium's top is at <paramref name="feet"/>: the same
        /// place and the same lens, turned with the monster, into <see cref="StageTexture"/>. Laid over the
        /// whole screen, the monster and its podium then stand still on the stage's spot whichever way the
        /// camera turns or wherever it goes. Null goes back to <see cref="Texture"/> and the front view.
        /// </summary>
        public void FilmAs(Camera stageCamera, Vector3 feet)
        {
            _stageFeet = feet;
            if (_stageCamera == stageCamera || _camera == null)
            {
                return;
            }

            _stageCamera = stageCamera;
            _camera.targetTexture = stageCamera != null ? StageTexture : Texture;
            _camera.ResetAspect();
            if (stageCamera == null)
            {
                _camera.fieldOfView = _baseFieldOfView;
            }
        }

        /// <summary>The live picture of the monster.</summary>
        public RenderTexture Texture
        {
            get
            {
                if (_texture == null)
                {
                    _texture = new RenderTexture(Pixels, Pixels, 24, RenderTextureFormat.ARGB32)
                    {
                        name = "MonsterPreview",
                        antiAliasing = 4
                    };
                }

                return _texture;
            }
        }

        /// <summary>True while the preview is being rendered.</summary>
        public bool Showing => _camera != null && _camera.enabled;

        void Awake()
        {
            _camera = GetComponent<Camera>();
            _baseFieldOfView = _camera.fieldOfView;
            _baseClear = _camera.clearFlags;
            _baseBackground = _camera.backgroundColor;
            _baseMask = _camera.cullingMask;
            _baseHdr = _camera.allowHDR;
            _camera.targetTexture = Texture;
            _camera.enabled = false;
            ShowPodium(false);
            PaintPodium();
        }

        /// <summary>Puts every part of the filmed monster on the stage layer, remembering where each was.</summary>
        void LendLayers()
        {
            Target.GetComponentsInChildren(true, _renderers);
            foreach (Renderer part in _renderers)
            {
                if (part.gameObject.layer != StageLayer)
                {
                    _lentLayers[part] = part.gameObject.layer;
                    part.gameObject.layer = StageLayer;
                }
            }
        }

        /// <summary>Gives every lent part its own layer back. A part since destroyed (a monster swapped) is skipped.</summary>
        void ReturnLayers()
        {
            foreach (System.Collections.Generic.KeyValuePair<Renderer, int> lent in _lentLayers)
            {
                if (lent.Key != null)
                {
                    lent.Key.gameObject.layer = lent.Value;
                }
            }

            _lentLayers.Clear();
        }

        void OnDestroy()
        {
            _camera.targetTexture = null;
            if (_texture != null)
            {
                _texture.Release();
            }

            if (_stageTexture != null)
            {
                _stageTexture.Release();
            }
        }

        /// <summary>Starts or stops rendering the preview.</summary>
        public void Show(bool show)
        {
            _camera.enabled = show;
            ShowPodium(show && _cutout);
        }

        void LateUpdate()
        {
            if (!_camera.enabled)
            {
                return;
            }

            // Stand in front of the monster if there is room; otherwise swing round to the nearest
            // open side, so the camera never ends up inside a building.
            float scale = Mathf.Max(Target.transform.lossyScale.y, 0.01f);
            float distance = (_cutout ? CutoutDistancePerScale : DistancePerScale) * scale;
            Vector3 focus = Target.transform.position + (Vector3.up * ((_cutout ? CutoutFocusPerScale : FocusHeightPerScale) * scale));
            float rise = (_cutout ? CutoutRisePerScale : CameraRisePerScale) * scale;
            Vector3 chosen = Target.transform.forward;
            float most = -1f;
            if (_cutout)
            {
                // Nothing but the monster and its podium is drawn, so a building in the way hides
                // nothing: always straight in front. A swapped monster or a new hat brings new parts
                // each time.
                LendLayers();
                PlacePodium(scale);
                most = distance;

                // On the home stage (story 053) the camera stands where the stage's camera stands against
                // the podium's spot, turned with the monster, which faces the stage's +Z.
                if (_stageCamera != null)
                {
                    Quaternion turn = Quaternion.Euler(0f, Target.transform.eulerAngles.y, 0f);
                    Transform seen = _stageCamera.transform;
                    transform.SetPositionAndRotation(Target.transform.position + (turn * (seen.position - _stageFeet)), turn * seen.rotation);
                    _camera.fieldOfView = _stageCamera.fieldOfView;
                    return;
                }
            }

            foreach (float angle in _cutout ? System.Array.Empty<float>() : SideAngles)
            {
                Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Target.transform.forward;
                float free = Physics.SphereCast(focus, 1f, direction, out RaycastHit hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : distance;
                if (free > most + 0.5f)
                {
                    most = free;
                    chosen = direction;
                }

                if (free >= distance)
                {
                    break;
                }
            }

            float actual = Mathf.Max(most, ClosestPerScale * scale);
            transform.position = focus + (chosen * actual) + (Vector3.up * rise);
            transform.LookAt(focus);

            // Closer than intended, the lens opens to keep the same amount of monster in the picture;
            // otherwise a street too narrow to stand back in cuts the head off.
            float halfHeight = Mathf.Tan(_baseFieldOfView * 0.5f * Mathf.Deg2Rad) * distance / actual;
            _camera.fieldOfView = Mathf.Min(MaxFieldOfView, 2f * Mathf.Atan(halfHeight) * Mathf.Rad2Deg);
        }
    }
}

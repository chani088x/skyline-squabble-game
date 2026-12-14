#if AUTOTEST
using System.Collections;
using System.Linq;
using SkylineSquabble.AI;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks the defence force: its NavMesh, patrols, senses, group attack and detours.</summary>
    public sealed partial class AutoPlayDriver
    {
        DefenceForce Force => Flow.Defence;
        MonsterState SimMe => Flow.Session.Simulation.Monsters[View.LocalSlot];
        MonsterState SimFoe => Flow.Session.Simulation.Monsters[1 - View.LocalSlot];

        IEnumerator StartDefenceMatch()
        {
            yield return StartPassiveSingle();
            yield return WaitUntil(() => Force.NavMeshReady && Force.Deployed, 20f, "the defence force is deployed");
            yield return WaitSeconds(0.3f);
        }

        /// <summary>A stretch of road with nothing on it: the road line through the middle of the map.</summary>
        static Vector2 RoadPoint(float along, bool alongX = true, float line = 20f)
        {
            return alongX ? new Vector2(along, line) : new Vector2(line, along);
        }

        /// <summary>
        /// Puts both monsters in the south-east corner. The tanks that patrol near it are taken out of
        /// play by every scenario here, so no tank under test can notice them.
        /// </summary>
        void HideMonsters()
        {
            float corner = Flow.Config.ArenaHalfSize - 12f;
            SimMe.Position = new Vector2(corner, -corner);
            SimFoe.Position = new Vector2(corner - 20f, -corner);
        }

        static float PathLength(NavMeshAgent agent)
        {
            Vector3[] corners = agent.path.corners;
            float length = 0f;
            for (int i = 1; i < corners.Length; i++)
            {
                length += (corners[i] - corners[i - 1]).magnitude;
            }

            return length;
        }

        IEnumerator DefenceSenseScenario()
        {
            yield return StartDefenceMatch();
            DefenceConfig config = Force.Config;
            int mine = View.LocalSlot;

            // The force and its NavMesh.
            NavMeshTriangulation mesh = NavMesh.CalculateTriangulation();
            Log("NavMesh baked in " + Force.BakeSeconds.ToString("F2") + " s: " + mesh.vertices.Length + " vertices, " + (mesh.indices.Length / 3) + " triangles");
            Check(mesh.vertices.Length > 200, "a NavMesh was baked at run time: " + mesh.vertices.Length + " vertices");
            Check(Force.Tanks.Count == config.TankCount, "the configured number of tanks exists: " + Force.Tanks.Count);
            Check(Force.Tanks.All(tank => tank.gameObject.activeInHierarchy && tank.Agent.isOnNavMesh), "every tank stands on the NavMesh");
            string kinds = string.Join(",", Force.Tanks.Select(tank => tank.Kind).Distinct().OrderBy(kind => kind));
            Check(kinds == "Heavy,Scout,Standard", "the force uses the base tank and both variants: " + kinds);
            Vector2 road = RoadPoint(0f);
            Check(NavMesh.SamplePosition(new Vector3(road.x, 0f, road.y), out NavMeshHit onRoad, 0.6f, NavMesh.AllAreas), "a road is walkable");
            int big = NearestStanding(BuildingSize.Large);
            Vector3 inside = new Vector3(Layout[big].Position.x, 0f, Layout[big].Position.y);
            bool nearEdge = NavMesh.SamplePosition(inside, out NavMeshHit edge, 12f, NavMesh.AllAreas);
            float gap = nearEdge ? new Vector2(edge.position.x - inside.x, edge.position.z - inside.z).magnitude : 99f;
            Check(gap >= Flow.Config.SpecOf(BuildingSize.Large).FootprintHalfSize, "a building's footprint is cut out of the NavMesh: nearest walkable point " + gap.ToString("F1") + " m from its centre");
            Vector3 roof = inside + (Vector3.up * Flow.Config.SpecOf(BuildingSize.Large).Height);
            Check(!NavMesh.SamplePosition(roof, out NavMeshHit onRoof, 1.5f, NavMesh.AllAreas), "a building's roof is not walkable");
            yield return Screenshot("01-tanks-deployed");

            // One tank, alone, standing on the road and looking along it.
            DefenceTank tank = Force.Tanks[0];
            Force.BenchAllExcept(tank);
            HideMonsters();
            Vector2 post = RoadPoint(-40f);
            tank.PlaceForTesting(post, 90f);
            tank.HoldPosition = true;
            tank.Calm();
            yield return WaitSeconds(1.5f);
            Check(tank.State == AlertState.Patrol && tank.Awareness <= 0f, "with no monster near, the tank stays on patrol");
            Check(!tank.IconAlert.activeSelf && !tank.IconQuestion.activeSelf, "a calm tank shows no mark");

            // Behind the tank: inside range, nothing in the way, but outside the view cone.
            SimMe.Position = post + (Vector2.left * 30f);
            yield return WaitSeconds(2.5f);
            Check(tank.State == AlertState.Patrol && tank.Awareness <= 0f, "a monster behind the tank is not seen: " + tank.State + " awareness " + tank.Awareness);

            // In front but beyond the range.
            SimMe.Position = post + (Vector2.right * (config.ViewRange * tank.SightFactor + 15f));
            yield return WaitSeconds(2f);
            Check(tank.State == AlertState.Patrol && tank.Awareness <= 0f, "a monster beyond the view range is not seen: " + tank.State);

            // In front and in range: suspicious first, then alert.
            int transitionsBefore = tank.TransitionCount;
            SimMe.Position = post + (Vector2.right * 30f);
            bool sawSuspicious = false;
            float alertDeadline = Time.realtimeSinceStartup + 4f;
            while (tank.State != AlertState.Alert && Time.realtimeSinceStartup < alertDeadline)
            {
                sawSuspicious |= tank.State == AlertState.Suspicious;
                yield return null;
            }

            Check(sawSuspicious, "the tank is suspicious before it is sure");
            Check(tank.State == AlertState.Alert && tank.TargetSlot == mine, "a monster in front, in range and in the open is spotted: " + tank.State);
            Check(tank.TransitionCount - transitionsBefore == 2, "two state changes were recorded: " + (tank.TransitionCount - transitionsBefore));
            Check(Force.TransitionLog.Count >= 2 && Force.TransitionLog[Force.TransitionLog.Count - 1].Contains("Suspicious->Alert"), "the change is in the log: " + Force.TransitionLog[Force.TransitionLog.Count - 1]);
            Check(tank.IconAlert.activeSelf && !tank.IconQuestion.activeSelf, "an alert tank shows the exclamation mark");
            yield return Screenshot("02-tank-alert");

            // Losing the monster: search where it was, then go back to patrol.
            HideMonsters();
            yield return WaitUntil(() => tank.State == AlertState.Search, config.LoseSightSeconds + 2f, "the tank starts searching");
            Check(tank.State == AlertState.Search && tank.IconQuestion.activeSelf, "a tank that lost the monster searches and shows the question mark");
            Check((tank.LastKnown - (post + (Vector2.right * 30f))).magnitude < 2f, "it remembers where the monster was last seen");
            yield return WaitUntil(() => tank.State == AlertState.Patrol, config.SearchSeconds + 3f, "the search ended");
            Check(tank.State == AlertState.Patrol, "after searching in vain the tank returns to patrol");

            // A building in the way blocks the view.
            Vector2 blockedTank = Vector2.zero;
            Vector2 blockedMonster = Vector2.zero;
            bool found = false;
            for (int j = 1; j < CityLayout.BlocksPerSide - 1 && !found; j++)
            {
                for (int i = 1; i < CityLayout.BlocksPerSide - 1 && !found; i++)
                {
                    Vector2 centre = CityLayout.BlockCenter(i, j);
                    Vector3 eye = new Vector3(centre.x - 20f, config.EyeHeight, centre.y);
                    Vector3 chest = new Vector3(centre.x + 20f, config.TargetHeight, centre.y);
                    if (Physics.Linecast(eye, chest, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        blockedTank = new Vector2(eye.x, eye.z);
                        blockedMonster = new Vector2(chest.x, chest.z);
                        found = true;
                    }
                }
            }

            Check(found, "found a block with buildings between two roads");
            tank.PlaceForTesting(blockedTank, 90f);
            tank.Calm();
            SimMe.Position = blockedMonster;
            yield return WaitSeconds(2.5f);
            float distance = (blockedMonster - blockedTank).magnitude;
            Check(tank.State == AlertState.Patrol && tank.Awareness <= 0f, "a monster " + distance.ToString("F0") + " m ahead but behind a building is not seen: " + tank.State + " awareness " + tank.Awareness);
            yield return Screenshot("03-view-blocked");

            // Hearing: a dash behind the tank makes it turn and look.
            HideMonsters();
            tank.PlaceForTesting(post, 90f);
            tank.Calm();
            yield return WaitSeconds(0.5f);
            SimMe.Position = post + (Vector2.left * 24f);
            yield return WaitSeconds(1.2f);
            Check(tank.State == AlertState.Patrol, "the monster arrives behind the tank unnoticed");
            int noisesBefore = Force.NoiseCount;
            yield return PulseKey(Key.LeftShift);
            yield return WaitUntil(() => tank.State != AlertState.Patrol, 1f, "the tank reacts to the dash");
            Check(Force.NoiseCount > noisesBefore, "the dash made a noise");
            Check(tank.NoisesHeard >= 1 && tank.LastTransition.Contains("heard"), "the tank heard it: " + tank.LastTransition);
            Check(tank.IconQuestion.activeSelf, "a tank that heard something shows the question mark");
            yield return Screenshot("04-heard-a-noise");
            yield return WaitUntil(() => tank.State == AlertState.Alert, 5f, "the tank turned and saw the monster");
            Check(tank.State == AlertState.Alert, "after turning towards the noise the tank sees the monster");

            // A noise too far away is not heard.
            HideMonsters();
            yield return WaitUntil(() => tank.State == AlertState.Search, config.LoseSightSeconds + 2f, "searching again");
            tank.Calm();
            int heard = tank.NoisesHeard;
            Force.MakeNoise(tank.Position + (Vector2.right * (config.DashNoise + 5f)), config.DashNoise);
            yield return WaitSeconds(0.3f);
            Check(tank.NoisesHeard == heard && tank.State == AlertState.Patrol, "a noise that does not carry to the tank is not heard");
            Force.MakeNoise(tank.Position + (Vector2.right * (config.DashNoise - 5f)), config.DashNoise);
            yield return WaitSeconds(0.3f);
            Check(tank.NoisesHeard == heard + 1 && tank.State == AlertState.Suspicious, "the same noise a little closer is heard");
        }

        IEnumerator DefenceFightScenario()
        {
            yield return StartDefenceMatch();
            DefenceConfig config = Force.Config;
            GameConfig game = Flow.Config;
            int mine = View.LocalSlot;
            config.RespawnSeconds = 3f;

            // One tank finds the monster, drives to its place and shoots.
            DefenceTank gunner = Force.Tanks[0];
            Force.BenchAllExcept(gunner);
            HideMonsters();
            Vector2 stand = RoadPoint(0f);
            SimMe.Position = stand;
            gunner.PlaceForTesting(stand + (Vector2.left * 45f), 90f);
            gunner.HoldPosition = true;
            gunner.Calm();
            yield return StandInTheOpen();
            SimMe.Position = stand;
            AimAt(gunner.Position);
            yield return WaitUntil(() => gunner.State == AlertState.Alert, 5f, "the tank spots the monster");
            gunner.HoldPosition = false;
            yield return WaitSeconds(0.6f);
            _lookTarget = null;
            Check(gunner.RoleIndex == 0 && config.Roles[0].Fires, "a lone tank takes the first job in the plan: " + (gunner.RoleIndex >= 0 ? config.Roles[gunner.RoleIndex].Name : "none"));
            float healthBefore = SimMe.Health;
            yield return WaitUntil(() => Force.ShellsFired >= 1, config.FireIntervalSeconds + 2f, "the tank fires");
            Check(GameObject.Find("Shell(Clone)") != null, "a shell is in the air");
            yield return Screenshot("05-tank-fires");
            yield return WaitUntil(() => Force.ShellsHit >= 1, config.ShellSeconds + 1f, "the shell lands");
            bool staggered = false;
            float watchUntil = Time.realtimeSinceStartup + 0.25f;
            while (Time.realtimeSinceStartup < watchUntil)
            {
                staggered |= InState(MyView.Animator, 0, MonsterView.StunnedState) || MyView.Animator.GetBool(MonsterView.StunnedParameter);
                yield return null;
            }

            Check(!staggered, "a shell does not play the stunned animation either");
            Check(Mathf.Abs((healthBefore - SimMe.Health) - (config.ShellDamage * gunner.DamageFactor)) < 0.01f, "a shell hurts a monster that stands still: " + (healthBefore - SimMe.Health));
            Check(SimMe.Action == MonsterAction.Free, "a shell does not stun");
            float standOff = (gunner.Position - SimMe.Position).magnitude;
            Log("tank holds " + standOff.ToString("F1") + " m from the monster; its job asks for " + config.Roles[0].Radius);
            Check(Mathf.Abs(standOff - config.Roles[0].Radius) < 8f, "the tank drove to its distance from the monster: " + standOff.ToString("F1"));

            // Stepping away after the shot: the shell lands where the monster was.
            int firedBefore = Force.ShellsFired;
            int hitBefore = Force.ShellsHit;
            yield return WaitUntil(() => Force.ShellsFired > firedBefore, config.FireIntervalSeconds + 2f, "the tank fires again");
            SimMe.Position = stand + (Vector2.right * 14f);
            yield return WaitSeconds(config.ShellSeconds + 0.4f);
            Check(Force.ShellsHit == hitBefore, "a monster that moves away is missed");

            // Jumping over the shell.
            firedBefore = Force.ShellsFired;
            yield return WaitUntil(() => Force.ShellsFired > firedBefore, config.FireIntervalSeconds + 2f, "the tank fires a third time");
            yield return WaitSeconds(config.ShellSeconds - 0.45f);
            SetKey(Key.Space, true);
            yield return WaitSeconds(0.9f);
            SetKey(Key.Space, false);
            Check(Force.ShellsHit == hitBefore, "a monster in the air above the shell is missed");

            // Three tanks: the one that sees the monster calls the others, and each takes its own place.
            HideMonsters();
            yield return WaitSeconds(0.3f);
            Force.Redeploy();
            yield return WaitSeconds(0.3f);
            DefenceTank first = Force.Tanks[0];
            DefenceTank second = Force.Tanks[1];
            DefenceTank third = Force.Tanks[2];
            Force.BenchAllExcept(first, second, third);
            HideMonsters();
            first.PlaceForTesting(stand + (Vector2.left * 45f), 90f);
            second.PlaceForTesting(RoadPoint(-60f, true, 60f), 270f);
            third.PlaceForTesting(RoadPoint(-60f, true, -20f), 270f);
            foreach (DefenceTank each in new[] { first, second, third })
            {
                each.HoldPosition = true;
                each.Calm();
            }

            yield return WaitSeconds(0.5f);
            Check(second.State == AlertState.Patrol && third.State == AlertState.Patrol, "the two tanks out of sight are calm");
            SimMe.Position = stand;
            yield return StandInTheOpen();
            SimMe.Position = stand;
            Force.DebugView = true;
            yield return WaitUntil(() => first.State == AlertState.Alert, 5f, "the first tank spots the monster");
            foreach (DefenceTank each in new[] { first, second, third })
            {
                each.HoldPosition = false;
            }

            yield return WaitUntil(() => second.ReportsReceived >= 1 && third.ReportsReceived >= 1, 2f, "the report reaches the others");
            Check(second.TargetSlot == mine && third.TargetSlot == mine, "the tanks that were told know which monster it is");
            Check(second.State != AlertState.Patrol && third.State != AlertState.Patrol, "the tanks that were told leave their patrol: " + second.State + ", " + third.State);
            Check(second.LastTransition.Contains("radio") || third.LastTransition.Contains("radio"), "they were called by radio: " + second.LastTransition);
            yield return WaitSeconds(0.6f);
            int[] roles = { first.RoleIndex, second.RoleIndex, third.RoleIndex };
            Check(roles.All(role => role >= 0) && roles.Distinct().Count() == 3, "each of the three tanks has its own job: " + string.Join(",", roles.Select(role => role >= 0 ? config.Roles[role].Name : "none")));
            float closest = Mathf.Min((first.SlotPosition - second.SlotPosition).magnitude, Mathf.Min((first.SlotPosition - third.SlotPosition).magnitude, (second.SlotPosition - third.SlotPosition).magnitude));
            Check(closest > 15f, "their places are spread around the monster: closest pair " + closest.ToString("F1") + " m apart");
            float secondBefore = (second.Position - second.SlotPosition).magnitude;
            float thirdBefore = (third.Position - third.SlotPosition).magnitude;
            yield return WaitSeconds(3f);
            AimAt(first.Position);
            yield return WaitSeconds(0.6f);
            _lookTarget = null;
            yield return Screenshot("06-group-attack-debug-view");
            Check((second.Position - second.SlotPosition).magnitude < secondBefore - 8f && (third.Position - third.SlotPosition).magnitude < thirdBefore - 8f, "the called tanks drive towards their places");
            GameObject cone = GameObject.Find("Debug_Cone_0");
            Check(cone != null && cone.GetComponent<LineRenderer>().enabled && cone.GetComponent<LineRenderer>().positionCount > 10, "the debug view draws each tank's view cone");
            GameObject path = GameObject.Find("Debug_Path_1");
            Check(path != null && path.GetComponent<LineRenderer>().enabled && path.GetComponent<LineRenderer>().positionCount >= 2, "the debug view draws each tank's path");
            yield return WaitUntil(() => second.State == AlertState.Alert || third.State == AlertState.Alert, 12f, "a called tank reaches the monster and sees it itself");
            Check(second.State == AlertState.Alert || third.State == AlertState.Alert, "a tank that was called ends up attacking too");
            Force.DebugView = false;

            // How long the thinking takes.
            float worst = 0f;
            float total = 0f;
            int frames = 0;
            float until = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < until)
            {
                worst = Mathf.Max(worst, Force.LastThinkMilliseconds);
                total += Force.LastThinkMilliseconds;
                frames++;
                yield return null;
            }

            Log("defence AI per frame: average " + (total / frames).ToString("F3") + " ms, worst " + worst.ToString("F3") + " ms over " + frames + " frames");
            Check(worst < 2f, "the defence AI stays inside its 2 ms budget: worst frame " + worst.ToString("F3") + " ms");

            // Walking over a tank flattens it; it comes back later.
            DefenceTank victim = first.State != AlertState.Disabled ? first : second;
            int flattenedBefore = Force.Flattened[mine];
            SimMe.Position = victim.Position + (Vector2.right * 1f);
            yield return WaitUntil(() => victim.State == AlertState.Disabled, 1f, "the tank is flattened");
            Check(Force.Flattened[mine] == flattenedBefore + 1, "the monster is credited with the tank: " + Force.Flattened[mine]);
            float highest = 0f;
            float flyUntil = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < flyUntil)
            {
                highest = Mathf.Max(highest, victim.transform.position.y);
                yield return null;
            }

            Check(!victim.Body.isKinematic && highest > 2f, "the flattened tank is thrown by physics: rose " + highest.ToString("F1") + " m");
            yield return Screenshot("07-tank-flattened");
            HideMonsters();
            yield return WaitUntil(() => victim.State == AlertState.Patrol, config.RespawnSeconds + 2f, "the tank comes back");
            Check(victim.State == AlertState.Patrol && victim.Agent.isOnNavMesh && victim.Body.isKinematic, "the tank returns to its patrol after a while");
        }

        IEnumerator DefencePathScenario()
        {
            yield return StartDefenceMatch();

            // Nothing lies on the ground to be picked up on the walk to the building: with a hammer in hand a
            // click swings it and lifts nothing.
            Flow.Config.GroundItemMax = 0;
            DefenceConfig config = Force.Config;
            config.RubbleSeconds = 16f;
            DefenceTank tank = Force.Tanks[4];
            Force.BenchAllExcept(tank);
            HideMonsters();

            // Patrol: the tank drives its loop corner by corner.
            Check(tank.Route.Length == 4, "the tank was given a four-corner patrol loop");
            float shortest = float.MaxValue;
            for (int i = 0; i < tank.Route.Length; i++)
            {
                Vector3 corner = tank.Route[i];
                Check(Mathf.Abs(corner.x - CityLayout.NearestRoad(corner.x)) < 1.5f && Mathf.Abs(corner.z - CityLayout.NearestRoad(corner.z)) < 1.5f, "patrol corner " + i + " is a road crossing: " + corner);
                shortest = Mathf.Min(shortest, (tank.Route[(i + 1) % 4] - corner).magnitude);
            }

            Check(shortest >= CityLayout.Pitch - 3f, "the loop goes round at least one block: shortest side " + shortest.ToString("F0") + " m");
            int next = tank.RouteIndex;
            Vector3 goal = tank.Route[next];
            Vector3 from = tank.Route[(next + 3) % 4];
            Vector3 start = goal + ((from - goal).normalized * 26f);
            tank.PlaceForTesting(new Vector2(start.x, start.z), 0f);
            tank.Calm();
            yield return WaitSeconds(0.4f);
            Check(tank.Agent.hasPath || tank.Agent.pathPending, "the tank asks the NavMesh for a path");
            float worstOffRoad = 0f;
            float speedSeen = 0f;
            float patrolUntil = Time.realtimeSinceStartup + 10f;
            while (tank.RouteIndex == next && Time.realtimeSinceStartup < patrolUntil)
            {
                Vector2 at = tank.Position;
                worstOffRoad = Mathf.Max(worstOffRoad, Mathf.Min(Mathf.Abs(at.x - CityLayout.NearestRoad(at.x)), Mathf.Abs(at.y - CityLayout.NearestRoad(at.y))));
                speedSeen = Mathf.Max(speedSeen, tank.Agent.velocity.magnitude);
                yield return null;
            }

            Check(tank.RouteIndex == (next + 1) % 4, "the tank reaches its patrol corner and turns to the next one");
            Check(worstOffRoad < CityLayout.RoadWidth * 0.5f, "it keeps to the road on the way: strayed " + worstOffRoad.ToString("F1") + " m from the centre line");
            Check(speedSeen > config.PatrolSpeed * tank.SpeedFactor * 0.7f && speedSeen < config.PatrolSpeed * tank.SpeedFactor * 1.2f, "it patrols at patrol speed: " + speedSeen.ToString("F1"));
            Check(tank.State == AlertState.Patrol, "it is still on patrol");
            yield return Screenshot("08-tank-patrols");

            // A detour: rubble on the road ahead makes the tank go round.
            Force.Redeploy();
            tank = Force.Tanks[0];
            Force.BenchAllExcept(tank);
            HideMonsters();
            yield return WaitSeconds(0.3f);
            Vector2 a = RoadPoint(-30f);
            Vector2 b = RoadPoint(30f);
            Vector2 middle = (a + b) * 0.5f;

            // The monster watches from down the road; the tank is made blind so it only drives.
            Force.BlindForTesting = true;
            SimMe.Position = a + (Vector2.left * 34f);
            yield return StandInTheOpen();
            _lookHeight = 0f;
            AimAt(middle);
            yield return WaitSeconds(0.8f);
            _lookTarget = null;
            tank.PlaceForTesting(a, 90f);
            tank.Calm();
            tank.Hear(b);
            yield return WaitUntil(() => tank.Agent.hasPath && !tank.Agent.pathPending, 2f, "a path to the far point");
            float straight = PathLength(tank.Agent);
            Check(Mathf.Abs(straight - (b - a).magnitude) < 4f, "with the road clear the path is straight: " + straight.ToString("F1") + " m");
            tank.PlaceForTesting(a, 90f);
            tank.Calm();
            Force.DebugView = true;
            float rubbleRadius = 4.6f;
            Force.AddRubble(middle, rubbleRadius);
            yield return WaitSeconds(1.3f);
            Check(Force.ActiveRubble == 1, "a rubble pile lies on the road");
            tank.Hear(b);
            yield return WaitUntil(() => tank.Agent.hasPath && !tank.Agent.pathPending, 2f, "a path round the rubble");
            float detour = PathLength(tank.Agent);
            Log("path length: clear " + straight.ToString("F1") + " m, with rubble " + detour.ToString("F1") + " m, corners " + tank.Agent.path.corners.Length);
            Check(detour > straight + 2f, "the path now goes round the rubble: " + detour.ToString("F1") + " m against " + straight.ToString("F1"));
            yield return Screenshot("09-detour-around-rubble");
            float nearest = float.MaxValue;
            float arriveBy = Time.realtimeSinceStartup + 25f;
            float nextCall = 0f;
            while ((tank.Position - b).magnitude > config.WaypointReach + 1f && Time.realtimeSinceStartup < arriveBy)
            {
                if (Time.realtimeSinceStartup >= nextCall)
                {
                    nextCall = Time.realtimeSinceStartup + 1.5f;
                    tank.Hear(b);
                }

                nearest = Mathf.Min(nearest, (tank.Position - middle).magnitude);
                yield return null;
            }

            Check((tank.Position - b).magnitude <= config.WaypointReach + 1f, "the tank still arrives: " + (tank.Position - b).magnitude.ToString("F1") + " m short");
            Check(nearest > rubbleRadius, "it never drove through the rubble: closest " + nearest.ToString("F1") + " m from its centre, radius " + rubbleRadius);
            Force.DebugView = false;

            // The rubble is cleared after a while and the road is straight again.
            yield return WaitUntil(() => Force.ActiveRubble == 0, config.RubbleSeconds + 2f, "the rubble is cleared");
            yield return WaitSeconds(0.8f);
            tank.PlaceForTesting(a, 90f);
            tank.Calm();
            tank.Hear(b);
            yield return WaitUntil(() => tank.Agent.hasPath && !tank.Agent.pathPending, 2f, "a path after clearing");
            Check(Mathf.Abs(PathLength(tank.Agent) - straight) < 2f, "once the rubble is gone the path is straight again: " + PathLength(tank.Agent).ToString("F1"));
            Force.BlindForTesting = false;

            // A real building landing leaves rubble and flattens tanks in the blast.
            SimMe.Position = RoadPoint(-10f);
            yield return WaitSeconds(0.3f);
            int building = NearestStanding(BuildingSize.Small);
            yield return WalkUntil(() => Layout[building].Position, () => EdgeDistance(building) <= Reach - 0.2f, 20f, "small building");
            AimAt(Layout[building].Position);
            yield return WaitSeconds(0.4f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => SimMe.IsHolding, 3f, "lifted a building");
            Vector2 landing = CityRouter.NearestRoadPoint(SimMe.Position + (Vector2.right * 28f));
            tank.PlaceForTesting(landing, 0f);
            tank.HoldPosition = true;
            tank.Calm();
            AimAt(landing);
            yield return WaitSeconds(0.6f);
            int flattenedBefore = Force.Flattened[View.LocalSlot];
            yield return PulseLeftMouse();
            yield return WaitUntil(() => Flow.Session.Simulation.Throws.Count == 0 && !SimMe.IsHolding, 4f, "the building landed");
            yield return WaitSeconds(0.3f);
            Check(Force.ActiveRubble == 1, "a landed building leaves rubble: " + Force.ActiveRubble);
            Check(tank.State == AlertState.Disabled && Force.Flattened[View.LocalSlot] == flattenedBefore + 1, "a tank in the blast is flattened: " + tank.State);
            yield return Screenshot("10-rubble-after-landing");
        }
    }
}
#endif

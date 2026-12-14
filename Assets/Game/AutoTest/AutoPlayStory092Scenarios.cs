#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using System.Text;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 092: the city's 3D models come from Blender. Step 1, the liftable buildings: every one in the city wears
    /// a Blender model of its weight class (<c>Building_Size_Look</c>) with its far-away model (<c>_LOD1</c>), and
    /// the pictures show the city and a building of each class by day and by night. The triangles drawn for the
    /// buildings are logged, to compare with the code-made ones.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How far in front of a building of each class (small, middle, large) the monster stands for its picture.</summary>
        static readonly float[] PictureDistances = { 14f, 20f, 30f };

        IEnumerator CityBuildingsScenario()
        {
            yield return StartPassiveSingle();
            CheckBuildingModels();

            View.Environment.SettleForTesting();
            yield return StandInTheOpen();
            yield return WaitSeconds(0.6f);
            LogDrawnBuildingTriangles("day city");
            yield return Screenshot("01-day-city");

            int picture = 2;
            foreach (BuildingSize size in new[] { BuildingSize.Small, BuildingSize.Medium, BuildingSize.Large })
            {
                int building = BuildingToPicture(size, out Vector2 spot);
                Check(building >= 0, "a " + size + " building stands with room in front of it");
                if (building < 0)
                {
                    continue;
                }

                // Looked at halfway up, so the picture shows its front rather than its roof.
                SimMe.Position = spot;
                _lookHeight = Flow.Config.SpecOf(size).Height * 0.5f;
                AimAt(Layout[building].Position);
                yield return WaitSeconds(0.9f);
                yield return Screenshot("0" + picture + "-day-" + size.ToString().ToLowerInvariant());
                picture++;
            }

            _lookHeight = 0f;
        }

        /// <summary>Every liftable building in the city wears a Blender model of its class and that model's far-away one.</summary>
        void CheckBuildingModels()
        {
            int liftable = 0;
            int wearing = 0;
            string first = null;
            for (int i = 0; i < Layout.Length; i++)
            {
                if (Layout[i].Size == BuildingSize.Huge)
                {
                    continue;
                }

                liftable++;
                BuildingView view = View.BuildingAt(i);
                Mesh body = MeshOf(view.Body);
                Mesh low = MeshOf(view.LowDetail);
                string model = "Building_" + Layout[i].Size + "_";
                bool blender = body != null && low != null && body.name.StartsWith(model) && low.name == body.name + "_LOD1"
                    && body.colors32.Length == body.vertexCount && view.GetComponent<LODGroup>() != null;
                wearing += blender ? 1 : 0;
                if (!blender && first == null)
                {
                    first = "building " + i + " (" + Layout[i].Size + ") wears " + (body != null ? body.name : "nothing") + " / " + (low != null ? low.name : "nothing");
                }
            }

            Check(liftable > 0 && wearing == liftable, "every liftable building wears a Blender model and its far-away one: " + wearing + " of " + liftable + (first != null ? "; " + first : string.Empty));
        }

        static Mesh MeshOf(Renderer renderer)
        {
            MeshFilter filter = renderer != null ? renderer.GetComponent<MeshFilter>() : null;
            return filter != null ? filter.sharedMesh : null;
        }

        /// <summary>
        /// The standing building of <paramref name="size"/> nearest the local monster with open road in front of its
        /// door (its +Z), away from the Ferris wheel, and where to stand there to see it whole; -1 when there is none.
        /// </summary>
        int BuildingToPicture(BuildingSize size, out Vector2 spot)
        {
            GameConfig game = Flow.Config;
            float distance = PictureDistances[(int)size];
            int best = -1;
            float bestDistance = float.MaxValue;
            spot = Vector2.zero;
            for (int i = 0; i < Layout.Length; i++)
            {
                if (Layout[i].Size != size || !View.IsStanding(i))
                {
                    continue;
                }

                Vector3 forward = View.BuildingAt(i).transform.forward;
                var front = new Vector2(forward.x, forward.z);
                Vector2 candidate = Layout[i].Position + (front.normalized * (game.SpecOf(size).FootprintHalfSize + distance));
                bool clear = true;
                for (int other = 0; other < Layout.Length && clear; other++)
                {
                    clear = !View.IsStanding(other)
                        || CollisionMath.DistanceToSquare(candidate, Layout[other].Position, game.SpecOf(Layout[other].Size).FootprintHalfSize) > game.MonsterRadius + 1f;
                }

                // Neither the spot nor the building near the wheel, which would stand in the picture.
                Vector2 wheel = Flow.Session.Simulation.Wheel.Position;
                clear = clear && Vector2.Distance(candidate, wheel) > game.WheelRadius + distance
                    && Vector2.Distance(Layout[i].Position, wheel) > game.WheelRadius + distance;
                float away = (Layout[i].Position - SimMe.Position).sqrMagnitude;
                if (clear && away < bestDistance)
                {
                    best = i;
                    bestDistance = away;
                    spot = candidate;
                }
            }

            return best;
        }

        /// <summary>Logs the triangles of the building models drawn just now, near and far, and per model.</summary>
        void LogDrawnBuildingTriangles(string label)
        {
            var perModel = new SortedDictionary<string, int>();
            int near = 0;
            int far = 0;
            for (int i = 0; i < Layout.Length; i++)
            {
                if (Layout[i].Size == BuildingSize.Huge)
                {
                    continue;
                }

                BuildingView view = View.BuildingAt(i);
                foreach (Renderer renderer in new[] { view.Body, view.LowDetail })
                {
                    Mesh mesh = MeshOf(renderer);
                    if (mesh == null || !renderer.isVisible)
                    {
                        continue;
                    }

                    int triangles = (int)(mesh.GetIndexCount(0) / 3);
                    if (renderer == view.Body)
                    {
                        near += triangles;
                    }
                    else
                    {
                        far += triangles;
                    }

                    perModel.TryGetValue(mesh.name, out int count);
                    perModel[mesh.name] = count + 1;
                }
            }

            var list = new StringBuilder();
            foreach (KeyValuePair<string, int> model in perModel)
            {
                list.Append(' ').Append(model.Key).Append('x').Append(model.Value);
            }

            Log("[city] " + label + ": building triangles drawn " + (near + far) + " (near models " + near + ", far models " + far + ");" + list);
        }
    }
}
#endif

#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 092 step 3, the street pieces: every driving car is the Blender car (CityStreet.fbx), every harbour
    /// stack is made of the Blender container painted the container colours, the plaza has the Blender fountain. The
    /// pictures show a container stack, the fountain and a car by day and by night, and the triangles drawn for them
    /// are logged next to what the code-made shapes had.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The pictures: the stack nearest the sea from its open corner (road on its west and south), the fountain from
        // a corner of the plaza, a car from its side; the monsters stand far off, out of them.
        static readonly Vector3 ContainersCamera = new Vector3(-14f, 9f, -17f);
        static readonly Vector3 FountainCamera = new Vector3(11f, 7f, -11f);
        const float FountainLookHeight = 2f;
        const float CarCameraSide = 6f;
        const float CarCameraHeight = 2.5f;
        const float StreetMonstersAway = 90f;

        // The plaza's fountain rim (city_street.py RIM) and white, for finding the models in the city's merged meshes.
        static readonly Color32 FountainRim = new Color32(0xF7, 0xB6, 0xCB, 0xFF);
        const byte StreetWhite = 250;

        IEnumerator CityStreetScenario()
        {
            yield return StartPassiveSingle();
            Flow.Config.GroundItemMax = 0;
            CityRuntime city = View.City;
            Check(city.CarModel != null && city.CarModel.name == "Street_Car" && city.ContainerModel != null && city.ContainerModel.name == "Street_Container"
                && city.FountainModel != null && city.FountainModel.name == "Street_Fountain", "the city has the Blender car, container and fountain");
            CheckCarsAreTheModel(city);
            CheckContainerStacks(city);
            CheckFountain(city);
            LogStreetTriangles(city);

            var target = new RenderTexture(TowerPictureWidth, TowerPictureHeight, 24);
            var cameraObject = new GameObject("StreetCamera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = TowerFieldOfView;
            camera.farClipPlane = 2000f;
            camera.targetTexture = target;
            camera.enabled = false;

            StaticBlocker stack = SouthernmostStack();
            Vector3 stackMiddle = new Vector3(stack.Center.x, stack.Height * 0.5f, stack.Center.y);
            Vector3 fountain = city.FountainPositions.Count > 0 ? city.FountainPositions[0] : Vector3.zero;
            View.Environment.SettleForTesting();
            MoveMonstersAwayFrom(new Vector2(fountain.x, fountain.z));
            yield return WaitSeconds(0.6f);
            yield return TowerPicture(camera, target, stackMiddle + ContainersCamera, stackMiddle, "01-day-containers");
            yield return TowerPicture(camera, target, fountain + FountainCamera, fountain + (Vector3.up * FountainLookHeight), "02-day-fountain");
            Transform car = CarToPicture(fountain);
            Check(car != null, "a car drives on the ground to be pictured");
            if (car != null)
            {
                Vector3 side = car.right * CarCameraSide;
                yield return TowerPicture(camera, target, car.position + side + (Vector3.up * CarCameraHeight), car.position + (Vector3.up * 0.6f), "03-day-car");
            }

            Object.Destroy(cameraObject);
            target.Release();
        }

        /// <summary>Every car of the traffic wears the Blender car.</summary>
        void CheckCarsAreTheModel(CityRuntime city)
        {
            int cars = 0;
            int modelled = 0;
            foreach (MeshFilter filter in TrafficCars(city))
            {
                cars++;
                modelled += filter.sharedMesh == city.CarModel ? 1 : 0;
            }

            Check(cars == city.TrafficSystem.TotalCars && modelled == cars, "every driving car is the Blender car: " + modelled + " of " + cars);
        }

        /// <summary>
        /// Every harbour stack is drawn from the container model: inside each stack's box the city's merged meshes
        /// have the containers' colours and nothing left white.
        /// </summary>
        void CheckContainerStacks(CityRuntime city)
        {
            int stacks = 0;
            int painted = 0;
            string first = null;
            foreach (StaticBlocker blocker in Flow.Config.City.Blockers)
            {
                if (blocker.Kind != BlockerKind.Containers)
                {
                    continue;
                }

                stacks++;
                var box = new Bounds(new Vector3(blocker.Center.x, blocker.Height * 0.5f, blocker.Center.y), new Vector3((blocker.HalfSize.x * 2f) + 0.1f, blocker.Height + 0.1f, (blocker.HalfSize.y * 2f) + 0.1f));
                int coloured = 0;
                int white = 0;
                foreach (Mesh mesh in DressingMeshes(city))
                {
                    Vector3[] vertices = mesh.vertices;
                    Color32[] colours = mesh.colors32;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        if (!box.Contains(vertices[i]))
                        {
                            continue;
                        }

                        Color32 colour = colours[i];
                        white += colour.r >= StreetWhite && colour.g >= StreetWhite && colour.b >= StreetWhite ? 1 : 0;
                        coloured += IsContainerColour(colour) ? 1 : 0;
                    }
                }

                // A container model's walls are most of its corners: a stack of n containers has at least n of them.
                int containers = 3 * Mathf.RoundToInt(blocker.Height / 2.6f);
                bool ok = white == 0 && coloured >= containers * city.ContainerModel.vertexCount / 2;
                painted += ok ? 1 : 0;
                if (!ok && first == null)
                {
                    first = "stack at " + blocker.Center + ": " + coloured + " corners in container colours for " + containers + " containers, " + white + " white";
                }
            }

            Check(stacks > 0 && painted == stacks, "every harbour stack is made of painted Blender containers: " + painted + " of " + stacks + (first != null ? "; " + first : string.Empty));
        }

        static bool IsContainerColour(Color32 colour)
        {
            foreach (Color each in CityRuntime.ContainerColors)
            {
                Color32 container = each;
                if (container.r == colour.r && container.g == colour.g && container.b == colour.b)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The plaza's fountain is the Blender model: its pink rim stands round the fountain's spot.</summary>
        void CheckFountain(CityRuntime city)
        {
            Check(city.FountainPositions.Count == 1, "the city has one fountain: " + city.FountainPositions.Count);
            if (city.FountainPositions.Count == 0)
            {
                return;
            }

            Vector3 spot = city.FountainPositions[0];
            int rim = 0;
            foreach (Mesh mesh in DressingMeshes(city))
            {
                Vector3[] vertices = mesh.vertices;
                Color32[] colours = mesh.colors32;
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 offset = vertices[i] - spot;
                    offset.y = 0f;
                    Color32 colour = colours[i];
                    rim += offset.magnitude <= 5.01f && colour.r == FountainRim.r && colour.g == FountainRim.g && colour.b == FountainRim.b ? 1 : 0;
                }
            }

            Check(rim > 0, "the fountain is the Blender model, its pink rim in the plaza: " + rim + " corners");
        }

        System.Collections.Generic.IEnumerable<Mesh> DressingMeshes(CityRuntime city)
        {
            foreach (MeshFilter filter in city.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name.StartsWith("Dressing_") && filter.sharedMesh != null)
                {
                    yield return filter.sharedMesh;
                }
            }
        }

        /// <summary>Logs the street pieces' triangles next to the code-made shapes they replace.</summary>
        void LogStreetTriangles(CityRuntime city)
        {
            int containers = 0;
            foreach (StaticBlocker blocker in Flow.Config.City.Blockers)
            {
                containers += blocker.Kind == BlockerKind.Containers ? 3 * Mathf.RoundToInt(blocker.Height / 2.6f) : 0;
            }

            var oldCar = new MeshBuilder();
            CityDressingShapes.Car(oldCar, Color.white);
            var oldContainer = new MeshBuilder();
            oldContainer.AddBox(Vector3.zero, Vector3.one, Color.white);
            var oldFountain = new MeshBuilder();
            oldFountain.AddCylinder(Vector3.zero, 5f, 1f, Color.white, 20);
            oldFountain.AddCylinder(Vector3.zero, 4.4f, 1.1f, Color.white, 20);
            oldFountain.AddCylinder(Vector3.zero, 1.1f, 3f, Color.white, 10);
            oldFountain.AddSphere(Vector3.up * 4.2f, new Vector3(1.3f, 1.7f, 1.3f), Color.white, 10, 8);
            int cars = city.TrafficSystem.TotalCars;
            Log("[city] street triangles: car " + Triangles(city.CarModel) + " x " + cars + " = " + (Triangles(city.CarModel) * cars) + " (code-made " + Triangles(oldCar.ToMesh("OldCar")) + " each)"
                + "; container " + Triangles(city.ContainerModel) + " x " + containers + " = " + (Triangles(city.ContainerModel) * containers) + " (code-made " + Triangles(oldContainer.ToMesh("OldContainer")) + " each)"
                + "; fountain " + Triangles(city.FountainModel) + " (code-made " + Triangles(oldFountain.ToMesh("OldFountain")) + ")");
        }

        /// <summary>The stack on the south side of the southernmost harbour block: open road to its west and south.</summary>
        StaticBlocker SouthernmostStack()
        {
            StaticBlocker found = default;
            float south = float.MaxValue;
            foreach (StaticBlocker blocker in Flow.Config.City.Blockers)
            {
                if (blocker.Kind == BlockerKind.Containers && blocker.Center.y < south)
                {
                    south = blocker.Center.y;
                    found = blocker;
                }
            }

            return found;
        }

        void MoveMonstersAwayFrom(Vector2 spot)
        {
            GameSimulation sim = Flow.Session.Simulation;
            for (int slot = 0; slot < sim.Monsters.Length; slot++)
            {
                sim.Monsters[slot].Position = spot + new Vector2(StreetMonstersAway, slot * MonstersApart);
            }
        }

        /// <summary>The traffic's cars: the children it made (it sits on the city's object, among the city's meshes).</summary>
        static System.Collections.Generic.IEnumerable<MeshFilter> TrafficCars(CityRuntime city)
        {
            Transform traffic = city.TrafficSystem.transform;
            for (int i = 0; i < traffic.childCount; i++)
            {
                Transform child = traffic.GetChild(i);
                if (child.name == "Car" && child.TryGetComponent(out MeshFilter filter))
                {
                    yield return filter;
                }
            }
        }

        /// <summary>The car on the ground nearest <paramref name="near"/>, for its picture.</summary>
        Transform CarToPicture(Vector3 near)
        {
            Transform best = null;
            float bestDistance = float.MaxValue;
            foreach (MeshFilter filter in TrafficCars(View.City))
            {
                Transform car = filter.transform;
                float distance = (car.position - near).sqrMagnitude;
                if (car.position.y < 0.1f && distance < bestDistance)
                {
                    best = car;
                    bestDistance = distance;
                }
            }

            return best;
        }
    }
}
#endif

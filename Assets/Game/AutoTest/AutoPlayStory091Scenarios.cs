#if AUTOTEST
using System.Collections;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 091: things on the ground rise in soap bubbles. Alone: a snack, a toy hammer, a water
    /// gun and a wheel ticket each rise in a bubble that holds the whole thing, moves with it and stays clear of the
    /// road; walking over one bursts its bubble (it grows and fades, drops fly, the burst sounds) and the next countdown
    /// takes the rest away without bursting them. Online: the client draws the host's thing in a bubble and sees it burst when picked up.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string BubbleShaderName = "SkylineSquabble/Bubble";

        /// <summary>The share of the radius the shader's wobble can pull the outline in by (its _WobbleAmount is 0.03; this leaves room).</summary>
        const float BubbleWobble = 0.04f;

        /// <summary>Lines out from a bubble's middle the outline is looked for on, and the share that must find it.</summary>
        const int OutlineLines = 24;
        const float OutlineShare = 0.75f;

        /// <summary>
        /// Pixels either side of where the sphere's edge falls that the outline is looked for in (it sits just outside,
        /// 1.6 pixels wide, and the wobble moves the edge by up to 3% of the radius), and how much darker than the
        /// band inside and the road outside it must be (0 to 1).
        /// </summary>
        const float OutlineSearch = 5f;
        const float OutlineDip = 0.08f;

        IEnumerator BubblesScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            GroundItemsView items = View.GroundItems;
            game.GroundItemMax = 0;
            Check(items.BubblePrefab != null && items.Particles != null, "the ground items have a bubble and the burst's particles");

            yield return StandInTheOpen();
            Vector2 forward = SimMe.Facing.normalized;
            var right = new Vector2(forward.y, -forward.x);
            Vector2 me = SimMe.Position;
            // The snack and the hammer stand in the far row: the other monster takes them from beyond, where nothing
            // else is within its reach.
            Vector2[] spots =
            {
                me + (forward * 22f) - (right * 3.5f),
                me + (forward * 22f) + (right * 3.5f),
                me + (forward * 14f) - (right * 3.5f),
                me + (forward * 14f) + (right * 3.5f)
            };
            GroundItemKind[] kinds = { GroundItemKind.SnackMedium, GroundItemKind.Hammer, GroundItemKind.WaterGun, GroundItemKind.WheelTicket };
            AimAt(me + (forward * 18f));
            yield return WaitSeconds(0.6f);

            // The four rise in bubbles.
            View.Environment.SettleForTesting();
            yield return WaitSeconds(0.3f);
            var spawned = new GroundItem[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                spawned[i] = sim.SpawnGroundItem(kinds[i], spots[i]);
            }

            yield return WaitSeconds(0.25f);
            for (int i = 0; i < kinds.Length; i++)
            {
                Transform body = items.BodyOf(spawned[i].Id);
                MeshRenderer bubble = items.BubbleOf(spawned[i].Id);
                Check(body != null && bubble != null && bubble.transform.parent == body, kinds[i] + " rises in a bubble on its body");
            }

            yield return Screenshot("01-day-rising");
            yield return WaitSeconds(1f);
            for (int i = 0; i < kinds.Length; i++)
            {
                CheckBubbleHolds(items, spawned[i], kinds[i].ToString());
            }

            yield return CheckBubblesFollow(items, spawned);
            yield return Screenshot("02-day-four-in-bubbles");
            yield return CheckOutlineOnScreen(items, spawned[2], kinds[2].ToString());
            yield return CheckOutlineOnScreen(items, spawned[3], kinds[3].ToString());

            // The other monster walks over the snack from beyond it, so the camera sees the bubble burst in front of it
            // (slowed down for the picture).
            MonsterState foe = sim.Monsters[1 - View.LocalSlot];
            int popsBefore = items.Pops;
            int soundsBefore = Flow.Audio.TimesPlayed(AudioDirector.Cue.BubblePop);
            yield return PopSlowly(items, spawned[0], foe, forward, "03-day-pop");
            Check(foe.Pouch == (int)GroundItemKind.SnackMedium, "the snack is in the other monster's pouch");
            Check(items.Pops == popsBefore + 1 && Flow.Audio.TimesPlayed(AudioDirector.Cue.BubblePop) == soundsBefore + 1, "one bubble burst with its sound: " + (items.Pops - popsBefore) + " bursts, " + (Flow.Audio.TimesPlayed(AudioDirector.Cue.BubblePop) - soundsBefore) + " sounds");

            // A second snack rises (out of reach of the local monster), and the hammer's bubble bursts.
            yield return WaitSeconds(0.6f);
            GroundItem secondSnack = sim.SpawnGroundItem(GroundItemKind.SnackMedium, spots[0]);
            yield return WaitSeconds(0.25f);
            Check(items.BubbleOf(secondSnack.Id) != null, "the second snack rises in a bubble");
            yield return Screenshot("04-second-rising");
            yield return WaitSeconds(1f);
            CheckBubbleHolds(items, secondSnack, "the second snack");
            yield return Screenshot("05-four-in-bubbles-again");
            yield return PopSlowly(items, spawned[1], foe, forward, "06-hammer-pop");
            Check(!foe.HandIsFree, "the hammer is in the other monster's hand");

            // The ticket bursts at full speed: the burst is over in its time and the bubble is gone.
            SimMe.Position = spawned[3].Position;
            yield return WaitUntil(() => SimMe.HasWheelTicket, 2f, "picked the ticket up");
            Check(items.PoppingNow == 1, "the ticket's bubble is bursting");
            yield return WaitSeconds(items.PopSeconds + 0.25f);
            Check(items.PoppingNow == 0 && FindBubbles() == 2, "the burst is over and only the two things left on the ground keep bubbles: " + FindBubbles());
            Check(items.Pops == popsBefore + 3 && Flow.Audio.TimesPlayed(AudioDirector.Cue.BubblePop) == soundsBefore + 3, "three bubbles burst with three sounds: " + (items.Pops - popsBefore));

            // The next countdown takes the water gun and the second snack away without bursting them.
            int popsAtEnd = items.Pops;
            int particlesAtEnd = Particles.AliveBurstParticles;
            sim.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 4f, "won");
            Check(items.Items.Count == 2 && FindBubbles() == 2, "the end of the match leaves the two things in their bubbles: " + items.Items.Count);
            yield return NextRound();
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Countdown || IsFighting, 12f, "the next round counts down");
            yield return WaitSeconds(0.2f);
            Check(items.Items.Count == 0 && FindBubbles() == 0 && items.PoppingNow == 0, "the countdown took them away: " + items.Items.Count + " things, " + FindBubbles() + " bubbles");
            Check(items.Pops == popsAtEnd, "and nothing burst: " + (items.Pops - popsAtEnd) + " bursts");
            Log("[bubbles] particles alive before the end " + particlesAtEnd + ", after the countdown " + Particles.AliveBurstParticles);
        }

        /// <summary>The bubble holds the whole model (allowing for the shader's wobble) and wears the bubble shader.</summary>
        void CheckBubbleHolds(GroundItemsView items, GroundItem item, string label)
        {
            Transform body = items.BodyOf(item.Id);
            MeshRenderer bubble = items.BubbleOf(item.Id);
            if (body == null || bubble == null)
            {
                Fail(label + " has no bubble");
                return;
            }

            Shader shader = bubble.sharedMaterial != null ? bubble.sharedMaterial.shader : null;
            Check(shader != null && shader.name == BubbleShaderName && shader.isSupported, label + "'s bubble uses the bubble shader: " + (shader != null ? shader.name + " supported " + shader.isSupported : "none"));

            Bounds box = body.GetComponent<MeshFilter>().sharedMesh.bounds;
            Vector3 center = bubble.transform.position;
            float radius = bubble.transform.lossyScale.x * 0.5f;
            float farthest = 0f;
            for (int corner = 0; corner < 8; corner++)
            {
                var local = new Vector3(
                    (corner & 1) == 0 ? box.min.x : box.max.x,
                    (corner & 2) == 0 ? box.min.y : box.max.y,
                    (corner & 4) == 0 ? box.min.z : box.max.z);
                farthest = Mathf.Max(farthest, Vector3.Distance(body.TransformPoint(local), center));
            }

            float bottom = center.y - radius;
            Log("[bubbles] " + label + ": bubble " + (radius * 2f).ToString("F2") + " m across, model reaches " + (farthest / radius).ToString("P0") + " of its radius, bottom " + bottom.ToString("F2") + " m above the road");
            Check(farthest <= radius * (1f - BubbleWobble), label + "'s bubble holds the whole model: " + farthest.ToString("F2") + " of " + radius.ToString("F2") + " m");
        }

        /// <summary>
        /// The navy outline goes round a bubble on screen: on lines out from its middle, near where the sphere's edge
        /// falls, there is a pixel darker than both the band inside and the road outside. (The first cartoon build lost
        /// it on half the edge, as the mesh was pulled in rather than pushed out on Direct3D.)
        /// </summary>
        IEnumerator CheckOutlineOnScreen(GroundItemsView items, GroundItem item, string label)
        {
            MeshRenderer bubble = items.BubbleOf(item.Id);
            Camera eye = View.MainCamera;
            if (bubble == null || eye == null)
            {
                Fail(label + " has no bubble or there is no camera to see its outline");
                yield break;
            }

            yield return new WaitForEndOfFrame();
            Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();

            // The sphere's edge as the camera sees it: the circle where the cone from the camera touches it.
            Vector3 centre = bubble.transform.position;
            float radius = bubble.transform.lossyScale.x * 0.5f;
            Vector3 toCentre = centre - eye.transform.position;
            float distance = toCentre.magnitude;
            Vector3 along = toCentre / distance;
            Vector3 side = Vector3.Cross(along, Vector3.up).normalized;
            Vector3 upward = Vector3.Cross(side, along);
            Vector3 rimCentre = centre - (along * (radius * radius / distance));
            float rimRadius = radius * Mathf.Sqrt(1f - ((radius * radius) / (distance * distance)));
            Vector2 middle = eye.WorldToScreenPoint(centre);

            int found = 0;
            for (int line = 0; line < OutlineLines; line++)
            {
                float angle = line * Mathf.PI * 2f / OutlineLines;
                Vector2 edge = eye.WorldToScreenPoint(rimCentre + (((side * Mathf.Cos(angle)) + (upward * Mathf.Sin(angle))) * rimRadius));
                Vector2 outward = (edge - middle).normalized;
                float darkest = 1f;
                for (float step = -OutlineSearch; step <= OutlineSearch; step += 1f)
                {
                    darkest = Mathf.Min(darkest, Luma(screen, edge + (outward * step)));
                }

                float inside = Luma(screen, edge - (outward * (OutlineSearch + 2f)));
                float outside = Luma(screen, edge + (outward * (OutlineSearch + 4f)));
                found += darkest < Mathf.Min(inside, outside) - OutlineDip ? 1 : 0;
            }

            Destroy(screen);
            Log("[bubbles] " + label + ": the outline shows on " + found + " of " + OutlineLines + " lines round the bubble");
            Check(found >= OutlineLines * OutlineShare, label + "'s bubble wears its outline all round: on " + found + " of " + OutlineLines + " lines");
        }

        static float Luma(Texture2D screen, Vector2 at)
        {
            Color pixel = screen.GetPixel(Mathf.RoundToInt(at.x), Mathf.RoundToInt(at.y));
            return (pixel.r * 0.3f) + (pixel.g * 0.59f) + (pixel.b * 0.11f);
        }

        /// <summary>Over a few frames of bobbing and turning, each bubble stays centred on its model.</summary>
        IEnumerator CheckBubblesFollow(GroundItemsView items, GroundItem[] spawned)
        {
            var startHeights = new float[spawned.Length];
            for (int i = 0; i < spawned.Length; i++)
            {
                startHeights[i] = items.BodyOf(spawned[i].Id).position.y;
            }

            float worst = 0f;
            float moved = 0f;
            float lowest = float.MaxValue;
            float until = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < until)
            {
                for (int i = 0; i < spawned.Length; i++)
                {
                    Transform body = items.BodyOf(spawned[i].Id);
                    Vector3 boxCenter = body.TransformPoint(body.GetComponent<MeshFilter>().sharedMesh.bounds.center);
                    Transform bubble = items.BubbleOf(spawned[i].Id).transform;
                    worst = Mathf.Max(worst, Vector3.Distance(boxCenter, bubble.position));
                    lowest = Mathf.Min(lowest, bubble.position.y - (bubble.lossyScale.x * 0.5f));
                    moved = Mathf.Max(moved, Mathf.Abs(body.position.y - startHeights[i]));
                }

                yield return null;
            }

            Check(moved > 0.02f && worst < 0.01f, "the bubbles bob with their things and stay centred on them: moved " + moved.ToString("F2") + " m, off by at most " + worst.ToString("F3") + " m");
            Check(lowest >= items.BubbleClearance - 0.01f, "no bubble dips into the road: the lowest bottom was " + lowest.ToString("F2") + " m up");
        }

        /// <summary>
        /// Brings <paramref name="taker"/> to a thing from beyond it (along <paramref name="away"/>, just within reach)
        /// with time slowed to a tenth, so the picture catches the burst in front of it: the bubble has left the body,
        /// grows and fades, and drops are flying.
        /// </summary>
        IEnumerator PopSlowly(GroundItemsView items, GroundItem item, MonsterState taker, Vector2 away, string picture)
        {
            int pops = items.Pops;
            int particles = Particles.AliveBurstParticles;
            Vector2 reach = item.Position + (away * (Flow.Config.MonsterRadius + Flow.Config.GroundItemRadius - 0.5f));
            Time.timeScale = 0.1f;
            float until = Time.realtimeSinceStartup + 6f;
            while (items.Pops == pops && Time.realtimeSinceStartup < until)
            {
                taker.Position = reach;
                yield return null;
            }

            Check(items.Pops > pops, "the bubble bursts as the thing is picked up");
            MeshRenderer bursting = items.PoppingBubble(items.PoppingNow - 1);
            float startScale = bursting != null ? bursting.transform.localScale.x : 0f;
            yield return WaitSeconds(0.5f);
            Check(bursting != null && bursting.transform.parent == items.transform && items.BodyOf(item.Id) == null, "the bubble left the thing as it was picked up");
            Check(bursting != null && bursting.transform.localScale.x > startScale, "the bursting bubble grows: " + startScale.ToString("F2") + " to " + (bursting != null ? bursting.transform.localScale.x.ToString("F2") : "gone"));
            Check(Particles.AliveBurstParticles > particles, "drops fly from it: " + particles + " to " + Particles.AliveBurstParticles + " particles");
            yield return Screenshot(picture);
            Time.timeScale = 1f;
            yield return WaitSeconds(items.PopSeconds + 0.25f);
            Check(items.PoppingNow == 0 && bursting == null, "the burst is over and the bubble is gone");
        }

        static int FindBubbles()
        {
            int count = 0;
            foreach (MeshRenderer renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                count += renderer.name.StartsWith("GroundItemBubble_") ? 1 : 0;
            }

            return count;
        }

        IEnumerator BubblesNetScenario(bool isHost)
        {
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            if (isHost)
            {
                yield return BubblesNetHost();
            }
            else
            {
                yield return BubblesNetClient();
            }
        }

        /// <summary>The host puts a toy hammer in front of the client's monster, then walks that monster over it.</summary>
        IEnumerator BubblesNetHost()
        {
            GameSimulation sim = Flow.Session.Simulation;
            Flow.Config.GroundItemMax = 0;
            MonsterState them = sim.Monsters[1 - View.LocalSlot];
            GroundItem item = sim.SpawnGroundItem(GroundItemKind.Hammer, them.Position + (them.Facing.normalized * 12f));
            Log("[bubbles] host: hammer " + item.Id + " at " + item.Position);
            yield return WaitSeconds(4f);
            float until = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < until && them.HandIsFree)
            {
                them.Position = item.Position;
                yield return null;
            }

            Check(!them.HandIsFree, "the client's monster picked the hammer up");
            yield return WaitSeconds(4f);
        }

        IEnumerator BubblesNetClient()
        {
            GroundItemsView items = View.GroundItems;
            yield return WaitUntil(() => items.Items.Count >= 1, 20f, "the host's hammer shows on the client");
            if (items.Items.Count == 0)
            {
                yield break;
            }

            GroundItemsView.Shown hammer = items.Items[items.Items.Count - 1];
            AimAt(hammer.Position);
            yield return WaitSeconds(1.5f);
            MeshRenderer bubble = items.BubbleOf(hammer.Id);
            Shader shader = bubble != null && bubble.sharedMaterial != null ? bubble.sharedMaterial.shader : null;
            Check(bubble != null && bubble.transform.parent == items.BodyOf(hammer.Id), "the client draws the hammer in a bubble");
            Check(shader != null && shader.name == BubbleShaderName && shader.isSupported, "with the bubble shader on the client");
            yield return Screenshot("07-client-bubble");

            int sounds = Flow.Audio.TimesPlayed(AudioDirector.Cue.BubblePop);
            yield return WaitUntil(() => items.Pops >= 1, 15f, "the hammer's bubble bursts on the client");
            Check(items.Pops == 1 && items.BodyOf(hammer.Id) == null, "the client saw it burst as it was picked up");
            Check(Flow.Audio.TimesPlayed(AudioDirector.Cue.BubblePop) == sounds + 1, "with the burst's sound");
            yield return Screenshot("08-client-pop");
            yield return WaitSeconds(items.PopSeconds + 0.3f);
            Check(items.PoppingNow == 0 && FindBubbles() == 0, "the burst is over on the client");
        }
    }
}
#endif

using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>Pushes every loose rigid body near an impact away from it.</summary>
    public static class PhysicsBlast
    {
        static readonly Collider[] Hits = new Collider[96];
        static readonly HashSet<Rigidbody> Pushed = new HashSet<Rigidbody>();

        /// <summary>Applies an explosion force around a point. Returns how many bodies were pushed.</summary>
        public static int Apply(Vector3 center, float radius, float speed)
        {
            Pushed.Clear();
            int count = Physics.OverlapSphereNonAlloc(center, radius, Hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Rigidbody body = Hits[i].attachedRigidbody;
                if (body != null && !body.isKinematic && Pushed.Add(body))
                {
                    body.AddExplosionForce(speed, center, radius, 0.6f, ForceMode.VelocityChange);
                }
            }

            return Pushed.Count;
        }
    }
}

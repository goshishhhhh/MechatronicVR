using System.Collections.Generic;
using UnityEngine;

namespace Ferry.Game
{
    /// <summary>Круглое препятствие на воде (скала). Лодка отталкивается и теряет скорость.</summary>
    public class Obstacle2D : MonoBehaviour
    {
        public static readonly List<Obstacle2D> All = new List<Obstacle2D>();

        [SerializeField, Min(0.1f)] private float radius = 1.5f;

        public float Radius => radius;

        public Vector2 Position => new Vector2(transform.position.x, transform.position.z);

        private void OnEnable() => All.Add(this);

        private void OnDisable() => All.Remove(this);

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}

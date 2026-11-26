using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    public class SlumDebrisParticle : MonoBehaviour
    {
        private Vector2 velocity;
        private float angularVel;
        private float lifetime;
        private float age;

        public void Initialize(Vector2 vel, float angVel, float life)
        {
            velocity = vel;
            angularVel = angVel;
            lifetime = Mathf.Max(0.1f, life);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age >= lifetime)
            {
                Destroy(gameObject);
                return;
            }
            velocity.y -= 18.5f * dt;
            transform.position += (Vector3)(velocity * dt);
            transform.Rotate(0f, 0f, angularVel * dt);
        }
    }
}

using System;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(ParticleSystem))]
public sealed class LegacyParticleDynamics : MonoBehaviour
{
    [Serializable]
    private sealed class Source
    {
        public float minSize, maxSize, minEnergy, maxEnergy, minEmission, maxEmission;
        public float minEmitterRange, emitterVelocityScale, angularVelocity, rndAngularVelocity;
        public float sizeGrow, damping = 1;
        public Vector3 localVelocity, worldVelocity, rndVelocity, tangentVelocity, force, rndForce;
        public bool worldSpace, rndRotation, oneShot, emit;
        public Color[] colors = Array.Empty<Color>();
    }

    private struct State
    {
        public ParticleSystem.Particle particle;
        public float angularVelocity;
    }

    [SerializeField] private Source source = new();

    private static readonly System.Random Random = new();
    private ParticleSystem system;
    private State[] live = Array.Empty<State>();
    private ParticleSystem.Particle[] visible = Array.Empty<ParticleSystem.Particle>();
    private Color32[] colors;
    private Vector3 previousPosition;
    private float emissionRemainder;
    private int liveCount;

#if UNITY_EDITOR
    public void Configure(string json)
    {
        source = JsonUtility.FromJson<Source>(json);
    }
#endif

    private void OnEnable()
    {
        system = GetComponent<ParticleSystem>();
        colors = Array.ConvertAll(source.colors, color => (Color32)color);
        previousPosition = transform.position;
        emissionRemainder = 0;
        liveCount = 0;
        system.Play(false);
        system.Pause(false);
    }

    private void OnDisable()
    {
        system.Clear(false);
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;

        if (dt < 0.0001f) return;

        Vector3 position = transform.position;
        Quaternion rotation = transform.rotation;

        if (source.emit && (!source.oneShot || liveCount == 0))
        {
            float rate = Between(source.minEmission, source.maxEmission);
            float amount = source.oneShot ? rate + 0.5f : emissionRemainder + rate * dt;
            int count = (int)amount;

            emissionRemainder = amount - count;
            Emit(count, dt, position, rotation);
        }

        previousPosition = position;

        if (liveCount == 0 && system.particleCount == 0) return;

        float decay = Mathf.Pow(source.damping, dt);
        float grow = Mathf.Pow(1 + source.sizeGrow, dt);

        for (int index = 0; index < liveCount;)
        {
            ref State state = ref live[index];
            ref ParticleSystem.Particle particle = ref state.particle;

            particle.remainingLifetime -= dt;

            if (particle.remainingLifetime <= 0)
            {
                state = live[--liveCount];
                continue;
            }

            Vector3 jitter = source.rndForce == Vector3.zero ? Vector3.zero : Vector3.Scale(source.rndForce, RandomCube());

            particle.velocity = particle.velocity * decay + (source.force + jitter) * dt;
            particle.position += particle.velocity * dt;
            particle.startSize *= grow;
            particle.rotation += state.angularVelocity * dt;

            if (colors.Length != 0)
            {
                float colorPosition = Mathf.Min(4 - 0.00001f, 4 * particle.remainingLifetime / particle.startLifetime);
                int key = (int)colorPosition;
                int weight = (int)((colorPosition - key) * 255 + 0.5f);
                Color32 from = colors[4 - key];
                Color32 to = colors[3 - key];

                particle.startColor = new Color32(Mix(from.r, to.r, weight), Mix(from.g, to.g, weight),
                    Mix(from.b, to.b, weight), Mix(from.a, to.a, weight));
            }

            visible[index] = particle;

            if (!source.worldSpace)
            {
                visible[index].position = position + rotation * particle.position;
                visible[index].velocity = rotation * particle.velocity;
            }

            index++;
        }

        system.SetParticles(visible, liveCount);
    }

    private void Emit(int count, float dt, Vector3 position, Quaternion rotation)
    {
        if (count == 0) return;

        int required = liveCount + count;

        if (required > live.Length)
        {
            int capacity = Mathf.Max(required, live.Length * 2);
            var main = system.main;

            Array.Resize(ref live, capacity);
            Array.Resize(ref visible, capacity);

            if (capacity > main.maxParticles) main.maxParticles = capacity;
        }

        Vector3 axes = system.shape.scale;
        Vector3 inherited = (position - previousPosition) * (source.emitterVelocityScale / dt);
        Vector3 baseVelocity = source.worldSpace
            ? source.worldVelocity + inherited
            : Quaternion.Inverse(rotation) * source.worldVelocity;

        for (; count > 0; count--)
        {
            // Unity 4 interpolates cubed radius, including authored shells outside the ellipsoid axes.
            float radius = Mathf.Pow(Between(source.minEmitterRange, 1), 1f / 3);
            Vector3 offset = Vector3.Scale(axes, InsideUnitSphere().normalized) * radius;
            Vector3 tangent = source.tangentVelocity;
            Vector3 velocity = source.localVelocity + Vector3.Scale(source.rndVelocity, InsideUnitSphere());

            velocity += tangent.x * new Vector3(offset.z, 0, -offset.x).normalized
                + tangent.y * new Vector3(offset.x, 0, -offset.y).normalized
                + tangent.z * offset.normalized;

            float lifetime = Between(source.minEnergy, source.maxEnergy);
            Vector3 center = source.worldSpace ? Vector3.Lerp(previousPosition, position, Sample()) : Vector3.zero;

            live[liveCount++] = new State
            {
                angularVelocity = source.angularVelocity + (2 * Sample() - 1) * source.rndAngularVelocity,
                particle = new ParticleSystem.Particle
                {
                    position = center + (source.worldSpace ? rotation * offset : offset),
                    velocity = baseVelocity + (source.worldSpace ? rotation * velocity : velocity),
                    startLifetime = lifetime,
                    remainingLifetime = lifetime + dt + 0.001f,
                    startSize = Between(source.minSize, source.maxSize),
                    rotation = source.rndRotation ? 360 * Sample() : 0,
                    startColor = new Color32(255, 255, 255, 255),
                    randomSeed = (uint)Random.Next(),
                },
            };
        }
    }

    private static byte Mix(byte from, byte to, int weight) => (byte)((from * 256 + (to - from) * weight) >> 8);

    private static float Sample() => Random.Next(8388608) / 8388607f;

    private static float Between(float minimum, float maximum)
    {
        float sample = Sample();

        return minimum * sample + maximum * (1 - sample);
    }

    private static Vector3 RandomCube() => new(2 * Sample() - 1, 2 * Sample() - 1, 2 * Sample() - 1);

    private static Vector3 InsideUnitSphere()
    {
        Vector3 sample;

        do sample = RandomCube();
        while (sample.sqrMagnitude > 1 || sample.sqrMagnitude == 0);

        return sample;
    }
}

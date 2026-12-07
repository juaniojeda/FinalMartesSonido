using UnityEngine;

[DisallowMultipleComponent]
internal sealed class CandleEmbers : MonoBehaviour
{
    [SerializeField] private Material softParticleMaterial;
    [SerializeField] private Transform[] candles;

    private Material emberMaterial;

    private void Start()
    {
        if (!softParticleMaterial)
            return;

        emberMaterial = new Material(softParticleMaterial) { name = "Ascua ámbar" };
        var amber = new Color(1f, 0.46f, 0.12f);
        emberMaterial.SetColor("_UnlitColor", amber);
        emberMaterial.SetColor("_EmissiveColor", amber * 380f);

        foreach (var candle in candles)
        {
            if (candle)
                AddEmbers(candle);
        }
    }

    private void AddEmbers(Transform candle)
    {
        var emitter = new GameObject("Chispas · " + candle.name);
        emitter.SetActive(false);
        emitter.transform.SetParent(transform, false);
        emitter.transform.SetPositionAndRotation(candle.position + Vector3.up * 0.035f, Quaternion.Euler(-90f, 0f, 0f));

        var particles = emitter.AddComponent<ParticleSystem>();
        var main = particles.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.16f, 0.39f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.009f, 0.022f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 10;

        var emission = particles.emission;
        emission.rateOverTime = new ParticleSystem.MinMaxCurve(2.1f, 4.1f);

        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 23f;
        shape.radius = 0.018f;

        var size = particles.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.45f), new Keyframe(0.18f, 1f), new Keyframe(1f, 0f)));

        particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = emberMaterial;
        emitter.SetActive(true);
    }

    private void OnDestroy()
    {
        if (emberMaterial)
            Destroy(emberMaterial);
    }
}

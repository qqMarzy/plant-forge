// Plant Forge · ветер для всех растений сцены (глобальные параметры шейдера)
using UnityEngine;

namespace PlantForge
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Plant Forge/Ветер")]
    public sealed class PlantForgeWind : MonoBehaviour
    {
        [Tooltip("Направление ветра по горизонтали (X и Z мира)")] public Vector2 direction = new Vector2(0.92f, 0.38f);
        [Range(0, 3), Tooltip("0 — штиль")] public float strength = 1f;
        [Range(0, 2), Tooltip("Насколько быстро меняются порывы")] public float gustiness = 0.4f;
        [Tooltip("Брать направление от поворота этого объекта (его ось Z)")] public bool useTransform;

        static readonly int WindId = Shader.PropertyToID("_PFWind");

        void OnEnable() => Apply();
        void Update() => Apply();
        void OnValidate() => Apply();
        void OnDisable() => Shader.SetGlobalVector(WindId, Vector4.zero);

        public void Apply()
        {
            Vector2 d = direction;
            if (useTransform) { var f = transform.forward; d = new Vector2(f.x, f.z); }
            if (d.sqrMagnitude < 1e-6f) d = new Vector2(0.92f, 0.38f);
            d.Normalize();
            Shader.SetGlobalVector(WindId, new Vector4(d.x, d.y, isActiveAndEnabled ? strength : 0, gustiness));
        }
    }
}

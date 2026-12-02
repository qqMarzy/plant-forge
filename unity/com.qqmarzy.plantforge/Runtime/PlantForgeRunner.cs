// ============================================================================
//  Plant Forge · служебный объект для игры
//
//  Появляется сам, когда первому растению в игре нужно пересобрать меш:
//  раз за кадр (после всех Update) раздаёт растениям время на пересборку —
//  не больше PlantForgeBudget.MillisecondsPerFrame, самым заметным первым.
// ============================================================================
using UnityEngine;

namespace PlantForge
{
    [AddComponentMenu("")]
    [DefaultExecutionOrder(10000)]
    public sealed class PlantForgeRunner : MonoBehaviour
    {
        static PlantForgeRunner instance;

        internal static void Ensure()
        {
            if (instance || !Application.isPlaying) return;
            var go = new GameObject("Plant Forge") { hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PlantForgeRunner>();
        }

        void LateUpdate() => PlantForgeBudget.Process();

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}

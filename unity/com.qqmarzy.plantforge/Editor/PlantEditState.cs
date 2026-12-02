// Plant Forge · то, что откатывает Undo в окне-конструкторе: JSON вида.
using UnityEngine;

namespace PlantForge.Editor
{
    public sealed class PlantEditState : ScriptableObject
    {
        public string json = "";
    }
}

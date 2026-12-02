// Plant Forge · вид растения как ассет Unity: внутри — тот же JSON, что и у веб-редактора
using System;
using UnityEngine;

namespace PlantForge
{
    /// <summary>Обычно это импортированный файл .plant (JSON веб-редактора); в игре вид можно создать и кодом: PlantSpecies.Create.</summary>
    public sealed class PlantSpecies : ScriptableObject
    {
        [SerializeField, TextArea(4, 30)] string json = "";
        [NonSerialized] Species cached;
        [NonSerialized] string cachedJson;
        [NonSerialized] int version;

        /// <summary>Меняется при каждой правке вида — растения по нему пересобираются.</summary>
        public int Version => version;
        public string Json
        {
            get => json;
            set { if (json == value) return; json = value; cached = null; version++; }
        }
        /// <summary>Разобранный вид. Не меняйте его напрямую — правьте копию и отдавайте в SetSpecies.</summary>
        public Species Species
        {
            get
            {
                if (cached != null && ReferenceEquals(cachedJson, json)) return cached;
                try { cached = string.IsNullOrWhiteSpace(json) ? Schema.NewSpecies(name) : Species.FromJson(json); }
                catch (Exception e)
                {
                    Debug.LogError($"Plant Forge: не удалось прочитать вид «{name}»: {e.Message}", this);
                    cached = Schema.NewSpecies(name);
                }
                cachedJson = json;
                return cached;
            }
        }
        public void SetSpecies(Species s) => Json = s.ToJsonText();

        void OnValidate() { cached = null; version++; }

        public static PlantSpecies Create(Species s)
        {
            var a = CreateInstance<PlantSpecies>();
            a.name = s.name;
            a.json = s.ToJsonText();
            return a;
        }
    }
}

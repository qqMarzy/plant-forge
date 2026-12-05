// Plant Forge · состояние экземпляра растения для сохранения и восстановления игровым кодом.
// Плагин сам ничего не пишет на диск: игра берёт PlantState (GrowingPlant.GetState), хранит как хочет
// и восстанавливает растение (GrowingPlant.Create(state, …) или plant.ApplyState(state)).
using System;
using UnityEngine;

namespace PlantForge
{
    /// <summary>Кто меняет возраст растения в игре.</summary>
    public enum GrowthMode
    {
        /// <summary>Растёт само: daysPerSecond дней роста за секунду игры (можно приостановить).</summary>
        Auto,
        /// <summary>Возраст меняет только внешний код (SetAge, SetGrowth, AdvanceAge, ApplyState).</summary>
        External,
    }

    /// <summary>Процедурное состояние экземпляра растения: всё, что нужно, чтобы собрать ту же форму заново.
    /// Обычная сериализуемая структура (JsonUtility, сериализация Unity, свой формат — на выбор игры).</summary>
    [Serializable]
    public struct PlantState
    {
        /// <summary>Версия формата этой структуры.</summary>
        public const int CurrentFormat = 1;
        public int format;

        /// <summary>Ссылка на ассет вида — для сохранений средствами Unity (ScriptableObject, сцена).
        /// В JSON ссылка не переносится между запусками: храните свой идентификатор (например, speciesName)
        /// и при восстановлении передайте вид явно.</summary>
        public PlantSpecies species;
        /// <summary>Имя ассета вида — подсказка для идентификации на стороне игры.</summary>
        public string speciesName;
        /// <summary>Отпечаток описания вида (FNV-1a 64 от его JSON). Не совпал с текущим — вид правили,
        /// форма может отличаться от сохранённой.</summary>
        public string speciesHash;
        /// <summary>Версия генератора формы (Builder.GeneratorVersion) на момент сохранения.</summary>
        public int generator;

        /// <summary>Зерно процедурной генерации: разные зёрна — разные растения одного вида.</summary>
        public int seed;
        /// <summary>Доля основного периода роста, 0…1 — единственный источник истины для возраста.</summary>
        public float growth;
        /// <summary>Возраст в днях роста (для справки: growth × длительность вида).</summary>
        public double ageDays;

        /// <summary>Опора: стена позади растения (лазающие органы ползут по ней) и расстояние до неё, м.</summary>
        public GrowingPlant.SupportMode support;
        public float wallDistance;
        /// <summary>Множитель детализации уровней (влияет на число граней).</summary>
        public float detail;

        /// <summary>Режим роста, скорость (дней роста за секунду) и пауза — поведение, а не форма.</summary>
        public GrowthMode mode;
        public float daysPerSecond;
        public bool paused;

        /// <summary>Отпечаток описания вида (тот же, что в speciesHash).</summary>
        public static string HashOf(PlantSpecies species)
        {
            if (!species) return null;
            string s = species.Json ?? "";
            unchecked
            {
                ulong h = 14695981039346656037UL;
                for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 1099511628211UL; }
                return h.ToString("x16");
            }
        }

        /// <summary>Совпадает ли вид с тем, с которым состояние сохранено.</summary>
        public bool MatchesSpecies(PlantSpecies other) => other && HashOf(other) == speciesHash;

        public override string ToString() =>
            $"{speciesName} · зерно {seed} · рост {growth:0.####} ({ageDays:0.##} дн) · {mode}{(paused ? ", пауза" : "")}";
    }
}

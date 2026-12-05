// ============================================================================
//  Plant Forge · управление растениями из игрового кода — примеры к разделу
//  «Управление из кода» в README пакета. Повесьте на любой объект, укажите вид
//  в поле Species и вызывайте методы из своего кода (или скопируйте нужное).
//
//  Плагин отвечает за форму и рост растения; правила игры (вода, свет, урожай,
//  цены) и хранение сохранений — на стороне игры.
// ============================================================================
using System.Collections.Generic;
using UnityEngine;

namespace PlantForge.Samples
{
    [AddComponentMenu("Plant Forge/Примеры/Управление из кода")]
    public class PlantApiExamples : MonoBehaviour
    {
        [Tooltip("Вид растения (ассет .plant)")] public PlantSpecies species;
        readonly List<GrowingPlant> garden = new List<GrowingPlant>();

        // 1. Создать растение: вид, зерно, доля роста 0…1, режим роста, место
        public GrowingPlant Plant(Vector3 position)
        {
            var plant = GrowingPlant.Create(species, seed: 42, growth: 0f, GrowthMode.External,
                                            position, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            garden.Add(plant);
            return plant;
        }

        // 2. Зерно: одно и то же зерно — то же растение, другое — другое растение того же вида
        public GrowingPlant PlantRandom(Vector3 position)
        {
            var plant = GrowingPlant.Create(species, Random.Range(1, int.MaxValue), 0f, GrowthMode.External,
                                            position, Quaternion.identity);
            garden.Add(plant);
            return plant;
        }

        //    …сразу на нужной стадии: возраст в днях роста (или Create с долей роста)
        public GrowingPlant PlantAt(Vector3 position, double ageDays)
        {
            var plant = GrowingPlant.CreateAtAge(species, 42, ageDays, GrowthMode.External, position, Quaternion.identity);
            garden.Add(plant);
            return plant;
        }

        // 3. Режим роста: Auto — растёт само, External — возраст задаёт только игра
        public void LetItGrow(GrowingPlant plant, float daysPerSecond)
        {
            plant.daysPerSecond = daysPerSecond;
            plant.Mode = GrowthMode.Auto;
        }
        public void TakeControl(GrowingPlant plant) => plant.Mode = GrowthMode.External;

        //    пауза собственного роста (Auto)
        public void Pause(GrowingPlant plant, bool pause)
        {
            if (pause) plant.PauseGrowth();
            else plant.ResumeGrowth();
        }

        // 4. Возраст по игровым часам: день игры = день роста (своё правило — например, без воды не растёт)
        public void OnGameHoursPassed(float hours)
        {
            foreach (var plant in garden)
                if (plant) plant.AdvanceAge(hours / 24.0);
        }

        public void SetStage(GrowingPlant plant)
        {
            plant.SetGrowth(0.5f);                  // половина основного периода роста; меш догоняет плавно
            plant.SetAge(12.0);                     // или 12 дней роста
            plant.SetGrowth(0f, immediate: true);   // сразу и точно, без плавного догона: перезапуск, загрузка
            Debug.Log($"{plant.name}: рост {plant.Growth:P0}, {plant.AgeDays:0.#} из {plant.GrowthDuration:0.#} дн, взрослое: {plant.IsFullyGrown}");
        }

        // 5. Состояние для сохранения — обычная структура; формат и место хранения выбирает игра
        public string Save(GrowingPlant plant) => JsonUtility.ToJson(plant.GetState());

        // 6. Восстановить: новое растение из состояния или то же состояние в существующее
        public GrowingPlant Load(string json, Vector3 position, Quaternion rotation)
        {
            var state = JsonUtility.FromJson<PlantState>(json);
            var found = FindSpecies(state.speciesName);   // как найти вид по сохранению — решает игра
            if (!state.MatchesSpecies(found))
                Debug.LogWarning($"Вид «{state.speciesName}» изменился после сохранения — форма может отличаться");
            var plant = GrowingPlant.Create(state, position, rotation, null, found);
            garden.Add(plant);
            return plant;
        }

        public void Restore(GrowingPlant plant, string json) =>
            plant.ApplyState(JsonUtility.FromJson<PlantState>(json), FindSpecies(null));

        PlantSpecies FindSpecies(string speciesName) => species;   // в примере один вид; в игре — свой справочник

        // 7. События
        public void Watch(GrowingPlant plant)
        {
            plant.Initialized += p => Debug.Log($"{p.name}: первое изображение готово");
            plant.StateChanged += p => Debug.Log($"{p.name}: возраст {p.AgeDays:0.##} дн");
            plant.FullyGrown += p => Debug.Log($"{p.name}: выросло");
            plant.GeometryReady += p => Debug.Log($"{p.name}: форма обновлена");
        }

        // 8. Что есть у растения сейчас
        public PlantDevelopment Inspect(GrowingPlant plant)
        {
            PlantDevelopment d = plant.GetDevelopment();
            if (d.HasRipeFruits) Debug.Log($"{plant.name}: можно собирать, спелых плодов {d.ripeFruits}");
            else if (d.HasFlowers) Debug.Log($"{plant.name}: цветёт ({d.flowers})");
            return d;
        }
    }
}

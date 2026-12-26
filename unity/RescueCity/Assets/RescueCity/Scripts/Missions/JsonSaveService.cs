using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using RescueCity.Contracts;
using RescueCity.Progression;
using UnityEngine;

namespace RescueCity.Missions
{
    /// <summary>Local JSON save slots stored in Application.persistentDataPath/saves (no cloud, offline).</summary>
    public sealed class JsonSaveService : ISaveService
    {
        readonly string _dir;

        [Serializable]
        sealed class SaveEnvelope
        {
            public string savedAtIso;
            public ProgressData data;
        }

        public JsonSaveService(string directory = null)
        {
            _dir = directory ?? Path.Combine(Application.persistentDataPath, "saves");
        }

        string SlotPath(int slot) => Path.Combine(_dir, $"slot{slot}.json");

        public Task<SaveSlotInfo> Load(int slot)
        {
            try
            {
                string path = SlotPath(slot);
                if (!File.Exists(path)) return Task.FromResult<SaveSlotInfo>(null);
                var env = JsonUtility.FromJson<SaveEnvelope>(File.ReadAllText(path));
                if (env?.data == null) return Task.FromResult<SaveSlotInfo>(null);
                env.data.Sanitize();
                DateTime.TryParse(env.savedAtIso, out var dt);
                return Task.FromResult(new SaveSlotInfo { slot = slot, savedAt = dt, data = env.data });
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] Failed to load slot {slot}: {e.Message}");
                return Task.FromResult<SaveSlotInfo>(null);
            }
        }

        public Task Save(int slot, ProgressData data)
        {
            try
            {
                Directory.CreateDirectory(_dir);
                var env = new SaveEnvelope { savedAtIso = DateTime.Now.ToString("o"), data = data ?? new ProgressData() };
                string path = SlotPath(slot);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(env, true));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] Failed to save slot {slot}: {e.Message}");
            }
            return Task.CompletedTask;
        }

        public Task Delete(int slot)
        {
            try
            {
                string path = SlotPath(slot);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Save] Failed to delete slot {slot}: {e.Message}");
            }
            return Task.CompletedTask;
        }

        public async Task<IReadOnlyList<SaveSlotInfo>> List()
        {
            var list = new List<SaveSlotInfo>(SaveConstants.SlotCount);
            for (int i = 0; i < SaveConstants.SlotCount; i++) list.Add(await Load(i));
            return list;
        }
    }
}

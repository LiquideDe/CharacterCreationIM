using Cysharp.Threading.Tasks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;

namespace CharacterCreation
{
    public class PsycanaCreator : DataCreator, IDataCreator, INameProvider
    {
        private readonly List<PsyData> _psyPowers = new();
        private Dictionary<string, PsyData> _psyPowerByName = new();
        public IReadOnlyList<PsyData> PsyPowers => _psyPowers;
        public PsyData PsyPowerByName(string name) => _psyPowerByName.GetValueOrDefault(name);
        public Type ItemType => typeof(PsyData);

        public async UniTask LoadAsync(CancellationToken cancellationToken = default)
        {
            _psyPowers.Clear();

            string basePath = Path.Combine(Application.streamingAssetsPath, "Психосилы");

            await LoadAndAddAsync<PsyPowersList, PsyData>("Психосилы.json",
                _psyPowers, cancellationToken, list => list.data, basePath);

            foreach (var item in _psyPowers)
                _psyPowerByName.Add(item.name,item);
        }

        public bool TryGet(string name, out object value)
        {
            value = PsyPowerByName(name);
            return value != null;
        }
    }

    [System.Serializable]
    public class PsyData
    {
        public string name;
        public string description;
        public string damage;
        public bool isObvious;
        public bool isLesser;
        public int warpCharge;
        public int range;
        public int testDifficulty;
        public string target;
        public string duration;
        public string specialization;
        public string rangeText;
        public string warpChargeText;
        public string alternativeNames;
        public string typeText;
        public int corruptionOnPurchase;
        public int experienceCost;
        public string requiredPower;
        public bool grantedByPsyker;
        public List<PsyTable> tables;

        public PsyData Copy() => (PsyData)MemberwiseClone();

        [Newtonsoft.Json.JsonIgnore]
        public string DisplayRange => string.IsNullOrWhiteSpace(rangeText) ? RangeTranslator.ToText(range) : rangeText;
        [Newtonsoft.Json.JsonIgnore]
        public string DisplayWarpCharge => string.IsNullOrWhiteSpace(warpChargeText) ? warpCharge.ToString() : warpChargeText;
        [Newtonsoft.Json.JsonIgnore]
        public string DisplayDescription
        {
            get
            {
                string result = description ?? string.Empty;
                if (tables == null) return result;
                for (int i = 0; i < tables.Count; i++)
                {
                    var table = tables[i];
                    var lines = new List<string>();
                    if (table?.rows != null)
                        foreach (var row in table.rows)
                        {
                            if (row?.cells == null || row.cells.Count == 0) continue;
                            var cells = new List<string>();
                            for (int j = 1; j < row.cells.Count; j++)
                            {
                                string heading = table.headers != null && j < table.headers.Count ? table.headers[j] : string.Empty;
                                cells.Add(string.IsNullOrWhiteSpace(heading) ? row.cells[j] : $"{heading}: {row.cells[j]}");
                            }
                            lines.Add(cells.Count == 0 ? row.cells[0] : $"{row.cells[0]} — {string.Join("; ", cells)}");
                        }
                    result = result.Replace($"{{{{table:{i}}}}}", string.Join("\n", lines));
                }
                return result;
            }
        }

    }

    [System.Serializable]
    public class PsyTable
    {
        public List<string> headers;
        public List<PsyTableRow> rows;
    }

    [System.Serializable]
    public class PsyTableRow
    {
        public List<string> cells;
    }

    [System.Serializable]
    public class PsyPowersList
    {
        public List<PsyData> data;
    }
}


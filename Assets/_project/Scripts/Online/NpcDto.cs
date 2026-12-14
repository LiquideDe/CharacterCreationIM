using System.Collections.Generic;
using CharacterCreation;

namespace OnlineIM
{
    public sealed class NpcDto
    {
        public string Name;
        public string Rank;
        public string Speed;
        public int CriticalWounds;
        public int Resolve;
        public int? Initiative;
        public int FatePoints;
        public string Patron;
        public string TenQuestions;

        public List<Characteristic> Characteristics { get; set; } = new();
        public List<EquipmentData> Equipments { get; set; } = new();
        public List<PsyData> PsyPowers { get; set; } = new();
        public List<SkillData> Skills { get; set; } = new();
        public List<SpecializationData> Specializations { get; set; } = new();
        public List<TalentData> Talents { get; set; } = new();
        public List<AugmeticData> Augmetics { get; set; } = new();
        public List<string> PsyDisciplineAccess { get; set; } = new();

        public void EnsureCollections()
        {
            Characteristics ??= new List<Characteristic>();
            Equipments ??= new List<EquipmentData>();
            PsyPowers ??= new List<PsyData>();
            Skills ??= new List<SkillData>();
            Specializations ??= new List<SpecializationData>();
            Talents ??= new List<TalentData>();
            Augmetics ??= new List<AugmeticData>();
            PsyDisciplineAccess ??= new List<string>();
        }
    }
}

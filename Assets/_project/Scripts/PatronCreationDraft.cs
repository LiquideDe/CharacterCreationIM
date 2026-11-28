using System.Collections.Generic;

namespace CharacterCreation
{
    /// <summary>Состояние создания покровителя, которое сохраняется между его экранами.</summary>
    public sealed class PatronCreationDraft
    {
        public string Faction;
        public PatronTemplate Template;
        public List<string> Possibilities = new();
        public List<string> Weaknesses = new();
        public List<string> AdditionalPossibilities = new();
        public List<string> AdditionalWeaknesses = new();
        public string Aspiration;
        public string AspirationDescription;
        public string Personality;
        public string PersonalityDescription;
    }
}

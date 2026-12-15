namespace OnlineIM
{
    public readonly struct AttackConfirmation
    {
        public string ActionId { get; }
        public bool Accepted { get; }
        public int Target { get; }
        public bool IsPsychic { get; }
        public string Error { get; }
        public int BonusSuccesses { get; }
        public int TargetModifier { get; }

        public AttackConfirmation(string actionId, bool accepted, int target, bool isPsychic, string error, int bonusSuccesses, int targetModifier)
        {
            ActionId = actionId;
            Accepted = accepted;
            Target = target;
            IsPsychic = isPsychic;
            Error = error;
            BonusSuccesses = bonusSuccesses;
            TargetModifier = targetModifier;
        }
    }
}

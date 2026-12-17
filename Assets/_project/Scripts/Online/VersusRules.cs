using System;

namespace OnlineIM
{
    /// <summary>Расчёты столкновения без изменения состояния персонажей.</summary>
    internal static class VersusRules
    {
        internal readonly struct Check
        {
            public readonly int Roll;
            public readonly int Target;
            public readonly bool Passed;
            public readonly int Degrees;

            public Check(int roll, int target, bool passed, int degrees)
            {
                Roll = roll;
                Target = target;
                Passed = passed;
                Degrees = degrees;
            }

            public int SignedDegrees => Passed ? Degrees : -Degrees;
        }

        public static Check CalculateCheck(int roll, int target, int modifier, int bonusSuccesses, CheckModifier advantage)
        {
            if (roll < 1 || roll > 100) throw new ArgumentOutOfRangeException(nameof(roll));
            if (modifier < -70 || modifier > 70 || modifier % 10 != 0) throw new ArgumentOutOfRangeException(nameof(modifier));
            if (bonusSuccesses < 0 || bonusSuccesses > 10) throw new ArgumentOutOfRangeException(nameof(bonusSuccesses));
            if ((int)advantage < (int)CheckModifier.None || (int)advantage > (int)CheckModifier.Disadvantage) throw new ArgumentOutOfRangeException(nameof(advantage));

            var reversed = roll == 100 ? 100 : roll % 10 * 10 + roll / 10;
            var finalRoll = advantage == CheckModifier.Advantage ? Math.Min(roll, reversed) :
                advantage == CheckModifier.Disadvantage ? Math.Max(roll, reversed) : roll;
            var effectiveTarget = checked(target + modifier);
            var rawPassed = finalRoll <= effectiveTarget;
            var rawDegrees = Math.Abs(effectiveTarget / 10 - finalRoll / 10);
            var adjustedDegrees = (rawPassed ? rawDegrees : -rawDegrees) + bonusSuccesses;
            return new Check(finalRoll, effectiveTarget, rawPassed || adjustedDegrees > 0, Math.Abs(adjustedDegrees));
        }

        public static int RangedBonus(Check attack, Check? defense)
        {
            var defenseSuccesses = defense.HasValue && defense.Value.Passed ? defense.Value.Degrees : 0;
            return Math.Max(0, attack.Degrees - defenseSuccesses);
        }

        public static int MeleeDifference(Check attack, Check defense) => attack.SignedDegrees - defense.SignedDegrees;

        public static int DamageAfterArmor(int damage, int baseArmor, int coverArmor, bool useCover, int penetration)
        {
            var armor = Math.Max(0L, (long)Math.Max(0, baseArmor) + (useCover ? Math.Max(0, coverArmor) : 0) - Math.Max(0, penetration));
            return (int)Math.Max(0L, (long)Math.Max(0, damage) - armor);
        }
    }
}

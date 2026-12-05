using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CharacterCreation
{
    /// <summary>Стабильные типы экипировки для сохраняемого JSON.</summary>
    public enum EquipmentKind
    {
        Equipment,
        Ammunition,
        WeaponUpgrade,
        Armor,
        MeleeWeapon,
        RangedWeapon,
        ForceField
    }

    /// <summary>
    /// Хранит полиморфную экипировку без зависимого от сборки поля $type.
    /// Старые сохранения с $type поддерживаются при чтении.
    /// </summary>
    public sealed class EquipmentDataJsonConverter : JsonConverter
    {
        private const string TypeProperty = "equipmentType";
        private const string LegacyTypeProperty = "$type";

        public override bool CanConvert(Type objectType) => typeof(EquipmentData).IsAssignableFrom(objectType);

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            if (value == null)
            {
                writer.WriteNull();
                return;
            }

            var equipment = (EquipmentData)value;
            var item = JObject.FromObject(equipment);
            item.AddFirst(new JProperty(TypeProperty, GetKind(equipment).ToString()));
            item.WriteTo(writer);
        }

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null) return null;

            var item = JObject.Load(reader);
            var kind = ReadKind(item);
            item.Remove(TypeProperty);
            item.Remove(LegacyTypeProperty);

            var equipment = Create(kind);
            using var itemReader = item.CreateReader();
            CreatePopulationSerializer(serializer).Populate(itemReader, equipment);
            return equipment;
        }

        private static JsonSerializer CreatePopulationSerializer(JsonSerializer source)
        {
            return new JsonSerializer
            {
                NullValueHandling = source.NullValueHandling,
                MissingMemberHandling = source.MissingMemberHandling,
                ObjectCreationHandling = source.ObjectCreationHandling,
                TypeNameHandling = TypeNameHandling.None
            };
        }

        private static EquipmentKind ReadKind(JObject item)
        {
            var value = item[TypeProperty]?.Value<string>();
            if (!string.IsNullOrWhiteSpace(value))
            {
                if (Enum.TryParse(value, true, out EquipmentKind kind)) return kind;
                throw new JsonSerializationException($"Неизвестный equipmentType: «{value}».");
            }

            var legacyType = item[LegacyTypeProperty]?.Value<string>();
            if (string.IsNullOrWhiteSpace(legacyType)) return EquipmentKind.Equipment;
            return LegacyKind(legacyType);
        }

        private static EquipmentKind LegacyKind(string legacyType)
        {
            var typeName = legacyType.Split(',')[0].Trim();
            return typeName switch
            {
                "CharacterCreation.EquipmentData" => EquipmentKind.Equipment,
                "CharacterCreation.AmmunitionData" => EquipmentKind.Ammunition,
                "CharacterCreation.WeaponUpgradeData" => EquipmentKind.WeaponUpgrade,
                "CharacterCreation.ArmorData" => EquipmentKind.Armor,
                "CharacterCreation.MeleeWeaponData" => EquipmentKind.MeleeWeapon,
                "CharacterCreation.RangedWeaponData" => EquipmentKind.RangedWeapon,
                "CharacterCreation.ForceFieldData" => EquipmentKind.ForceField,
                _ => throw new JsonSerializationException($"Неизвестный устаревший тип экипировки: «{legacyType}».")
            };
        }

        private static EquipmentData Create(EquipmentKind kind)
        {
            return kind switch
            {
                EquipmentKind.Equipment => new EquipmentData(),
                EquipmentKind.Ammunition => new AmmunitionData(),
                EquipmentKind.WeaponUpgrade => new WeaponUpgradeData(),
                EquipmentKind.Armor => new ArmorData(),
                EquipmentKind.MeleeWeapon => new MeleeWeaponData(),
                EquipmentKind.RangedWeapon => new RangedWeaponData(),
                EquipmentKind.ForceField => new ForceFieldData(),
                _ => throw new JsonSerializationException($"Неподдерживаемый equipmentType: «{kind}».")
            };
        }

        private static EquipmentKind GetKind(EquipmentData equipment)
        {
            switch (equipment)
            {
                case AmmunitionData: return EquipmentKind.Ammunition;
                case WeaponUpgradeData: return EquipmentKind.WeaponUpgrade;
                case ArmorData: return EquipmentKind.Armor;
                case RangedWeaponData: return EquipmentKind.RangedWeapon;
                case MeleeWeaponData: return EquipmentKind.MeleeWeapon;
                case ForceFieldData: return EquipmentKind.ForceField;
                case EquipmentData when equipment.GetType() == typeof(EquipmentData): return EquipmentKind.Equipment;
                default: throw new JsonSerializationException($"Неподдерживаемый класс экипировки: «{equipment.GetType().Name}».");
            }
        }
    }
}

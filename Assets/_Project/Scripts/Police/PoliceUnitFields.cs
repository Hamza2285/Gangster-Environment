using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace OpenworldCrime.Police
{
    /// <summary>
    /// Reads and sets Inspector fields of the police units at runtime, by name. The units, their prefabs and the scene belong to
    /// another developer and expose no setter for these tuning values, so <see cref="PoliceFieldRules"/> and
    /// <see cref="PoliceCarConduct"/> adjust the live instances instead of the files (nothing is saved; an asset is never touched).
    /// A field that was renamed or retyped is reported once and left alone.
    /// </summary>
    internal static class PoliceUnitFields
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly HashSet<string> reported = new HashSet<string>();

        public static bool Set<T>(Object target, string fieldName, T value)
        {
            FieldInfo field = Find(target, fieldName, typeof(T));
            if (field == null) return false;
            field.SetValue(target, value);
            return true;
        }

        public static T Get<T>(Object target, string fieldName) where T : class
        {
            FieldInfo field = Find(target, fieldName, typeof(T));
            return field != null ? field.GetValue(target) as T : null;
        }

        private static FieldInfo Find(Object target, string fieldName, System.Type valueType)
        {
            if (target == null) return null;
            FieldInfo field = target.GetType().GetField(fieldName, Flags);
            if (field != null && (field.FieldType.IsAssignableFrom(valueType) || valueType.IsAssignableFrom(field.FieldType))) return field;
            string key = target.GetType().Name + "." + fieldName;
            if (reported.Add(key))
                Debug.LogWarning($"[{nameof(PoliceUnitFields)}] {key} was not found as {valueType.Name}; that police rule is not applied.", target);
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => reported.Clear();
    }
}

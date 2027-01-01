using System;
using System.Collections;
using System.Reflection;
using DDEN.Shared;

namespace DDEN.NetPerfTracker
{
    public partial class NetPerfTrackerPlugin
    {
        private int PlayerCount => Mp.TogetherReady ? DictionaryCount("Together.ScavPlayer", "ClientIdToPlayerDict") : -1;
        private int SyncCount => Mp.TogetherReady ? DictionaryCount("Together.NetObjectRegistry", "SyncRegistry") : -1;
        private static bool NetworkRunning => Mp.IsRunning;
        private int DictionaryCount(string typeName, string fieldName)
        {
            string key = typeName + "." + fieldName;
            if (!_dictionaryFields.TryGetValue(key, out var field))
            {
                Type type = Reflect.Type(typeName);
                if (type == null) return -1; // Do not permanently cache a plugin that is not loaded yet.
                field = type.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                _dictionaryFields[key] = field;
            }
            return (field?.GetValue(null) as IDictionary)?.Count ?? -1;
        }
    }
}

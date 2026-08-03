using System;
using UnityEngine;

namespace HKMirror
{
    /// <summary>
    /// PlayerData accessor core. Strongly typed properties are generated from the player's Assembly-CSharp.dll.
    /// </summary>
    public static partial class PlayerDataAccess
    {
        public static T Get<T>(string name)
        {
            var playerData = global::PlayerData.instance;
            if (playerData == null) throw new InvalidOperationException("PlayerData.instance is not ready.");

            var type = typeof(T);
            if (type == typeof(bool)) return (T)(object)playerData.GetBool(name);
            if (type == typeof(int)) return (T)(object)playerData.GetInt(name);
            if (type == typeof(float)) return (T)(object)playerData.GetFloat(name);
            if (type == typeof(string)) return (T)(object)playerData.GetString(name);
            if (type == typeof(Vector3)) return (T)(object)playerData.GetVector3(name);
            return playerData.GetVariable<T>(name);
        }

        public static void Set<T>(string name, T value)
        {
            var playerData = global::PlayerData.instance;
            if (playerData == null) throw new InvalidOperationException("PlayerData.instance is not ready.");

            var type = typeof(T);
            if (type == typeof(bool)) { playerData.SetBool(name, (bool)(object)value); return; }
            if (type == typeof(int)) { playerData.SetInt(name, (int)(object)value); return; }
            if (type == typeof(float)) { playerData.SetFloat(name, (float)(object)value); return; }
            if (type == typeof(string)) { playerData.SetString(name, (string)(object)value); return; }
            if (type == typeof(Vector3)) { playerData.SetVector3(name, (Vector3)(object)value); return; }
            playerData.SetVariable(name, value);
        }
    }
}

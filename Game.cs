using System;
using UnityEngine;
#if SPT41
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
#else
using Il2CppInterop.Runtime;
#endif

namespace DynamicLights
{
    /// <summary>
    /// The same object of the game, for lists. SPT 5.0 hands out a new wrapper each time, only its address stays;
    /// in SPT 4.1 the object itself is enough.
    /// </summary>
    internal readonly struct Key : IEquatable<Key>
    {
#if SPT41
        private readonly object _value;

        private Key(object value)
        {
            _value = value;
        }

        internal static Key Of(object value) => new Key(value);

        public bool Equals(Key other) => ReferenceEquals(_value, other._value);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(_value);
#else
        private readonly IntPtr _value;

        private Key(IntPtr value)
        {
            _value = value;
        }

        internal static Key Of(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase value) => new Key(value.Pointer);

        public bool Equals(Key other) => _value == other._value;

        public override int GetHashCode() => _value.GetHashCode();
#endif
        public override bool Equals(object other) => other is Key key && Equals(key);
    }

    internal static class Game
    {
#if SPT41
        internal static T TryCast<T>(this object value)
            where T : class => value as T;

        private static readonly AccessTools.FieldRef<TracersLight, List<TracersLight.TracerInfo>> TracerList =
            AccessTools.FieldRefAccess<TracersLight, List<TracersLight.TracerInfo>>("TracerInfos");

        /// <summary>The tracers in this picture.</summary>
        internal static List<TracersLight.TracerInfo> Tracers(
            this TracersLight tracersLight) => TracerList(tracersLight);

        private static readonly AccessTools.FieldRef<TracersLight, bool> ClearMesh =
            AccessTools.FieldRefAccess<TracersLight, bool>("_isMeshShouldBeCleared");

        /// <summary>The game empties its drawing in the next picture without tracers.</summary>
        internal static void ClearMeshLater(this TracersLight tracersLight) => ClearMesh(tracersLight) = true;

        internal static void BeforePicture(Action what) =>
            Application.onBeforeRender += new UnityEngine.Events.UnityAction(what);
#else
        internal static Il2CppSystem.Collections.Generic.List<TracersLight.TracerInfo> Tracers(
            this TracersLight tracersLight) => tracersLight.TracerInfos;

        internal static void ClearMeshLater(this TracersLight tracersLight) =>
            tracersLight._isMeshShouldBeCleared = true;

        internal static void BeforePicture(Action what) =>
            Application.add_onBeforeRender(DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(what));
#endif
    }
}

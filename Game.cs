using System;
using UnityEngine;
#if SPT41
using System.Runtime.CompilerServices;
#endif

namespace DynamicLights
{
    /// <summary>The same object of the game, for lists. SPT 5.0 hands out a new wrapper each time, only its address stays; in SPT 4.1 the object itself is enough.</summary>
    internal readonly struct Key : IEquatable<Key>
    {
#if SPT41
        private readonly object _it; private Key(object it) { _it = it; }
        internal static Key Of(object it) => new Key(it);
        public bool Equals(Key other) => ReferenceEquals(_it, other._it);
        public override int GetHashCode() => RuntimeHelpers.GetHashCode(_it);
#else
        private readonly IntPtr _it; private Key(IntPtr it) { _it = it; }
        internal static Key Of(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase it) => new Key(it.Pointer);
        public bool Equals(Key other) => _it == other._it;
        public override int GetHashCode() => _it.GetHashCode();
#endif
        public override bool Equals(object other) => other is Key key && Equals(key);
    }

    internal static class Game
    {
#if SPT41
        internal static T TryCast<T>(this object it) where T : class => it as T;
        private static readonly HarmonyLib.AccessTools.FieldRef<TracersLight, System.Collections.Generic.List<TracersLight.TracerInfo>> List = HarmonyLib.AccessTools.FieldRefAccess<TracersLight, System.Collections.Generic.List<TracersLight.TracerInfo>>("TracerInfos");
        /// <summary>The tracers in this picture.</summary>
        internal static System.Collections.Generic.List<TracersLight.TracerInfo> Tracers(this TracersLight of) => List(of);
        internal static void BeforePicture(Action what) => Application.onBeforeRender += new UnityEngine.Events.UnityAction(what);
#else
        internal static Il2CppSystem.Collections.Generic.List<TracersLight.TracerInfo> Tracers(this TracersLight of) => of.TracerInfos;
        internal static void BeforePicture(Action what) => Application.add_onBeforeRender(Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(what));
#endif
    }
}

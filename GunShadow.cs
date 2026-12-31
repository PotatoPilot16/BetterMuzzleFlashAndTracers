using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DynamicLights
{
    /// <summary>
    /// The parts of a gun right beside its muzzle flash throw no shadow in it. The light is only about 5 cm from a
    /// muzzle brake, so its shadow, holes and all, would cover a whole wall. They are taken out for the pictures in
    /// which the flash is lit, and put back right after them. The rest of the gun and the shooter keep their shadow.
    /// </summary>
    internal static class GunShadow
    {
        private struct HiddenPart
        {
            public Renderer Renderer;
            public ShadowCastingMode Mode;
            public bool IsOnlyShadow;
        }

        private sealed class Gun
        {
            public Transform Root;
            public Renderer[] Parts;
            public float ListedAt;
        }

        // seconds, after that the parts are listed again: attachments come and go
        private const float ListAge = 3f;

        private static readonly Dictionary<Key, Gun> Guns = new Dictionary<Key, Gun>();
        private static readonly List<HiddenPart> HiddenParts = new List<HiddenPart>();
        private static readonly HashSet<int> OutOfShadow = new HashSet<int>();
        private static bool _logged;

        /// <summary>
        /// Attached to MuzzleManager.UpdateLights: the game has looked for the light of a gun, after its attachments
        /// have changed too. Here both are known, the light and the gun it belongs to.
        /// </summary>
        public static void AfterLightFound(MuzzleManager __instance)
        {
            if (__instance == null || __instance.Light == null || __instance.Hierarchy == null)
            {
                return;
            }

            Guns[Key.Of(__instance.Light)] = new Gun
            {
                Root = __instance.Hierarchy
            };
        }

        /// <summary>The gun is gone.</summary>
        internal static void Forget(MuzzleLight light)
        {
            if (light is not null)
            {
                Guns.Remove(Key.Of(light));
            }
        }

        /// <summary>
        /// Right before a picture: the parts closer to the light than reach, in m. Restore has to follow before the
        /// next picture.
        /// </summary>
        internal static void Hide(MuzzleLight light, Vector3 position, float reach)
        {
            var gun = FindGun(light);

            if (gun == null)
            {
                return;
            }

            if (gun.Parts == null || Time.unscaledTime - gun.ListedAt > ListAge)
            {
                gun.Parts = gun.Root.GetComponentsInChildren<Renderer>(false);
                gun.ListedAt = Time.unscaledTime;
            }

            int nearBefore = OutOfShadow.Count;
            int hiddenBefore = HiddenParts.Count;

            foreach (var renderer in gun.Parts)
            {
                if (renderer != null && renderer.bounds.SqrDistance(position) < reach * reach)
                {
                    HidePart(renderer);
                }
            }

            if (!_logged)
            {
                _logged = true;
                int nearCount = OutOfShadow.Count - nearBefore;
                int hiddenCount = HiddenParts.Count - hiddenBefore;
                Plugin.Log.LogInfo($"Muzzle flash: {nearCount} of {gun.Parts.Length} parts of the gun are right "
                    + $"beside it and throw no shadow in it, {nearCount - hiddenCount} of them had none already");
            }
        }

        private static Gun FindGun(MuzzleLight light)
        {
            var key = Key.Of(light);

            if (Guns.TryGetValue(key, out var known) && known.Root != null)
            {
                return known;
            }

            // a gun with more than one of these lights: the one it hangs under
            foreach (var gun in Guns.Values)
            {
                if (gun.Root != null && light.transform.IsChildOf(gun.Root))
                {
                    Guns[key] = gun;
                    return gun;
                }
            }

            return null;
        }

        private static void HidePart(Renderer renderer)
        {
            OutOfShadow.Add(renderer.GetInstanceID());
            var mode = renderer.shadowCastingMode;

            if (mode == ShadowCastingMode.Off)
            {
                return;
            }

            // a part that is only there for its shadow would become visible with the shadow switched off
            bool isOnlyShadow = mode == ShadowCastingMode.ShadowsOnly;

            if (isOnlyShadow && renderer.forceRenderingOff)
            {
                return;
            }

            HiddenParts.Add(new HiddenPart
            {
                Renderer = renderer,
                Mode = mode,
                IsOnlyShadow = isOnlyShadow
            });

            if (isOnlyShadow)
            {
                renderer.forceRenderingOff = true;
            }
            else
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        /// <summary>Is this a part of a gun that throws no shadow in this picture?</summary>
        internal static bool IsHidden(Renderer renderer) =>
            OutOfShadow.Count > 0 && OutOfShadow.Contains(renderer.GetInstanceID());

        /// <summary>First thing in every frame: everything as it was.</summary>
        internal static void Restore()
        {
            if (OutOfShadow.Count == 0)
            {
                return;
            }

            foreach (var part in HiddenParts)
            {
                if (part.Renderer == null)
                {
                    continue;
                }

                if (part.IsOnlyShadow)
                {
                    part.Renderer.forceRenderingOff = false;
                }
                else
                {
                    part.Renderer.shadowCastingMode = part.Mode;
                }
            }

            HiddenParts.Clear();
            OutOfShadow.Clear();
        }
    }
}
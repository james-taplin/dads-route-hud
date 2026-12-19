using System;
using UnityEngine;
using UnityModManagerNet;

namespace DvMod.HeadsUpDisplay
{
    internal static class ManagerGuidance
    {
        private static UnityModManager.ModEntry? source;
        private static Func<TrainCar, string>? read;
        private static float nextRead;
        private static TrainCar? previous;
        internal static string Text { get; private set; } = "";

        internal static void Update(TrainCar? car)
        {
            if (car == null)
            {
                previous = null;
                Text = "";
                return;
            }
            if (previous == car && Time.unscaledTime < nextRead) return;
            nextRead = Time.unscaledTime + 0.25f;
            previous = car;
            Text = "";
            try
            {
                var active = UnityModManager.modEntries.Find(m => m.Active && m.Info.Id == "DadsRouteManager");
                if (source != active)
                {
                    source = active;
                    read = null;
                    var method = active?.Assembly?.GetType("DadsRouteManager.Main")?
                        .GetMethod("GetHudText", new[] { typeof(TrainCar) });
                    if (method != null && method.IsStatic && method.ReturnType == typeof(string))
                        read = (Func<TrainCar, string>)method.CreateDelegate(typeof(Func<TrainCar, string>));
                }
                Text = read?.Invoke(car) ?? "";
            }
            catch (Exception ex)
            {
                read = null;
                Main.mod?.Logger.Warning("Route Manager guidance unavailable. " + ex.Message);
            }
        }
    }
}

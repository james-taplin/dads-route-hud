using QuantitiesNet;
using System;

namespace DvMod.HeadsUpDisplay
{
    public class FloatQueryDataProvider : DataProvider<float>
    {
        private readonly Func<TrainCar, float?> provider;
        private readonly Func<float, string> formatter;
        private float lastValue = float.NaN;
        private string lastText = "";
        private IFormatProvider? lastCulture;
        private bool loggedFailure;

        public FloatQueryDataProvider(string label, Func<TrainCar, float?> provider, Func<float, string> formatter, IComparable? order = null, bool hidden = false)
        : base(label, order, hidden)
        {
            this.provider = provider;
            this.formatter = formatter;
        }

        public override bool TryGetFormatted(TrainCar car, out string s)
        {
            if (TryGetValue(car, out var v))
            {
                var culture = System.Globalization.CultureInfo.CurrentCulture;
                if (v != lastValue || !ReferenceEquals(culture, lastCulture))
                {
                    lastText = formatter(v);
                    lastCulture = culture;
                    lastValue = v;
                }
                s = lastText;
                return true;
            }
            s = "";
            return false;
        }

        public override bool TryGetValue(TrainCar car, out float v)
        {
            float? result = null;
            try { result = provider(car); }
            catch (Exception exception)
            {
                if (!loggedFailure)
                {
                    Main.mod?.Logger.Warning(Label + " unavailable: " + exception.Message);
                    loggedFailure = true;
                }
            }
            if (!result.HasValue || !DrivingMath.IsFinite(result.Value))
            {
                v = default;
                return false;
            }
            v = (float)result;
            return true;
        }
    }

    public class QuantityQueryDataProvider<D> : DataProvider<Quantity<D>>, IQuantityProvider
    where D : IDimension, new()
    {
        private readonly Func<TrainCar, Quantity<D>?> provider;
        private bool loggedFailure;

        public QuantityQueryDataProvider(
            string label,
            Func<TrainCar, Quantity<D>?> provider,
            IComparable? order = null,
            bool hidden = false) : base(label, order, hidden)
        {
            this.provider = provider;
        }

        private static readonly Dimension dimension = Dimension.ForType<D>();
        public Dimension Dimension => dimension;
        private double lastScalar = double.NaN;
        private double lastShown = double.NaN;
        private int lastPrecision;
        private Unit? lastUnit;
        private IFormatProvider? lastCulture;
        private string lastText = "";

        public override bool TryGetFormatted(TrainCar car, out string s)
        {
            if (TryGetValue(car, out var v))
            {
                var settings = Main.settings.drivingInfoSettings.GetProviderSettings(this);
                if (settings.TryGetUnit(Dimension, out var unit))
                {
                    var culture = System.Globalization.CultureInfo.CurrentCulture;
                    var sameFormat = ReferenceEquals(unit, lastUnit)
                        && settings.precision == lastPrecision && ReferenceEquals(culture, lastCulture);
                    if (!sameFormat || v.Scalar != lastScalar)
                    {
                        var shown = v.In(unit);
                        if (!sameFormat || !DrivingMath.SameDigits(shown, lastShown, settings.precision))
                        {
                            lastText = shown.ToString("F" + settings.precision, culture) + " " + unit.Symbol;
                            lastShown = shown;
                        }
                        lastScalar = v.Scalar;
                        lastUnit = unit;
                        lastPrecision = settings.precision;
                        lastCulture = culture;
                    }
                    s = lastText;
                    return true;
                }
            }
            s = "";
            return false;
        }

        public override bool TryGetValue(TrainCar car, out Quantity<D> v)
        {
            Quantity<D>? result = null;
            try { result = provider(car); }
            catch (Exception exception)
            {
                if (!loggedFailure)
                {
                    Main.mod?.Logger.Warning(Label + " unavailable: " + exception.Message);
                    loggedFailure = true;
                }
            }
            if (result != null && !double.IsNaN(result.Scalar) && !double.IsInfinity(result.Scalar))
            {
                v = result;
                return true;
            }
#pragma warning disable CS8625
            v = default;
#pragma warning restore CS8625
            return false;
        }
    }
}

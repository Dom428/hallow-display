// Hallow Display 1.1 - brightness that follows the sun. Sunrise and sunset are worked out on this PC from a place you type in (a city
// from the built-in list below, or "lat, long") - no location service, no internet. The level glides from the night level to the day
// level over a transition centred on sunrise (and back around sunset). Times are in this PC's time zone.
// The sun maths is the classic almanac algorithm (US Naval Observatory, "Almanac for Computers", 1990): about a minute off at most.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowDisplay
{
    public class SunTimes
    {
        public DateTime? Rise, Set;          // local (the time zone asked for)
        public bool AlwaysUp, AlwaysDown;    // midnight sun / polar night
        public string Text()
        {
            if (AlwaysUp) return "the sun doesn't set today";
            if (AlwaysDown) return "the sun doesn't rise today";
            return "sunrise " + (Rise.HasValue ? Rise.Value.ToString("HH:mm") : "-") + ", sunset " + (Set.HasValue ? Set.Value.ToString("HH:mm") : "-");
        }
    }

    public static class SunMath
    {
        const double Zenith = 90.833;   // official sunrise / sunset (refraction + the sun's radius)
        static double Rad(double d) { return d * Math.PI / 180; }
        static double Deg(double r) { return r * 180 / Math.PI; }
        static double Norm(double v, double max) { v %= max; return v < 0 ? v + max : v; }

        // hours after UTC midnight of `date`; null + polar flag when it doesn't happen that day
        public static double? EventUtc(DateTime date, double lat, double lon, bool rise, out bool alwaysUp, out bool alwaysDown)
        {
            alwaysUp = alwaysDown = false;
            int n = date.DayOfYear;
            double lngHour = lon / 15;
            double t = n + ((rise ? 6 : 18) - lngHour) / 24;
            double M = 0.9856 * t - 3.289;
            double L = Norm(M + 1.916 * Math.Sin(Rad(M)) + 0.020 * Math.Sin(Rad(2 * M)) + 282.634, 360);
            double RA = Norm(Deg(Math.Atan(0.91764 * Math.Tan(Rad(L)))), 360);
            RA += Math.Floor(L / 90) * 90 - Math.Floor(RA / 90) * 90;
            RA /= 15;
            double sinDec = 0.39782 * Math.Sin(Rad(L)), cosDec = Math.Cos(Math.Asin(sinDec));
            double cosH = (Math.Cos(Rad(Zenith)) - sinDec * Math.Sin(Rad(lat))) / (cosDec * Math.Cos(Rad(lat)));
            if (cosH > 1) { alwaysDown = true; return null; }
            if (cosH < -1) { alwaysUp = true; return null; }
            double H = (rise ? 360 - Deg(Math.Acos(cosH)) : Deg(Math.Acos(cosH))) / 15;
            double T = H + RA - 0.06571 * t - 6.622;
            return Norm(T - lngHour, 24);
        }

        // sunrise / sunset on the local date `day` in time zone `tz`
        public static SunTimes Times(DateTime day, double lat, double lon, TimeZoneInfo tz)
        {
            var st = new SunTimes(); bool up, down, up2, down2;
            var r = EventUtc(day, lat, lon, true, out up, out down);
            var s = EventUtc(day, lat, lon, false, out up2, out down2);
            if (r == null || s == null)
            {
                // one of them missing: polar day or night (decided by where the sun is at local noon)
                st.AlwaysUp = up || up2; st.AlwaysDown = !st.AlwaysUp && (down || down2);
                return st;
            }
            st.Rise = Local(day, r.Value, tz); st.Set = Local(day, s.Value, tz);
            return st;
        }
        static DateTime Local(DateTime day, double utcHours, TimeZoneInfo tz)
        {
            var utc = new DateTime(day.Year, day.Month, day.Day, 0, 0, 0, DateTimeKind.Utc).AddHours(utcHours);
            var loc = TimeZoneInfo.ConvertTimeFromUtc(utc, tz ?? TimeZoneInfo.Local);
            // the UT hour can belong to the day before / after in local time - pull it onto the asked-for date
            if (loc.Date < day.Date) loc = TimeZoneInfo.ConvertTimeFromUtc(utc.AddDays(1), tz ?? TimeZoneInfo.Local);
            else if (loc.Date > day.Date) loc = TimeZoneInfo.ConvertTimeFromUtc(utc.AddDays(-1), tz ?? TimeZoneInfo.Local);
            return DateTime.SpecifyKind(loc, DateTimeKind.Unspecified);
        }
    }

    // where you are: "London", "lisbon, pt", "51.51, -0.13", "40.7N 74.0W"
    public static class Places
    {
        public class Place { public string Name; public double Lat, Lon; }
        // a small built-in list (no internet): capitals and big cities on every continent
        static readonly string[] Table = {
            "London, UK|51.507|-0.128", "Manchester, UK|53.481|-2.243", "Edinburgh, UK|55.953|-3.188", "Dublin, Ireland|53.350|-6.260",
            "Paris, France|48.857|2.352", "Lyon, France|45.764|4.836", "Marseille, France|43.296|5.370", "Brussels, Belgium|50.847|4.357",
            "Amsterdam, Netherlands|52.370|4.895", "Rotterdam, Netherlands|51.924|4.478", "Luxembourg|49.612|6.130", "Berlin, Germany|52.520|13.405",
            "Hamburg, Germany|53.551|9.994", "Munich, Germany|48.135|11.582", "Cologne, Germany|50.938|6.960", "Frankfurt, Germany|50.110|8.682",
            "Zurich, Switzerland|47.377|8.541", "Geneva, Switzerland|46.204|6.143", "Vienna, Austria|48.208|16.373", "Prague, Czechia|50.075|14.438",
            "Warsaw, Poland|52.230|21.012", "Krakow, Poland|50.065|19.945", "Budapest, Hungary|47.498|19.040", "Bratislava, Slovakia|48.149|17.107",
            "Copenhagen, Denmark|55.676|12.568", "Oslo, Norway|59.914|10.752", "Bergen, Norway|60.391|5.322", "Tromso, Norway|69.649|18.956",
            "Stockholm, Sweden|59.329|18.069", "Gothenburg, Sweden|57.709|11.975", "Helsinki, Finland|60.170|24.938", "Reykjavik, Iceland|64.147|-21.942",
            "Tallinn, Estonia|59.437|24.754", "Riga, Latvia|56.950|24.105", "Vilnius, Lithuania|54.687|25.280", "Madrid, Spain|40.417|-3.704",
            "Barcelona, Spain|41.385|2.173", "Valencia, Spain|39.470|-0.376", "Seville, Spain|37.389|-5.984", "Lisbon, Portugal|38.722|-9.139",
            "Porto, Portugal|41.158|-8.629", "Rome, Italy|41.903|12.496", "Milan, Italy|45.464|9.190", "Naples, Italy|40.852|14.268",
            "Athens, Greece|37.984|23.728", "Istanbul, Turkey|41.008|28.978", "Ankara, Turkey|39.934|32.860", "Bucharest, Romania|44.427|26.103",
            "Sofia, Bulgaria|42.698|23.322", "Belgrade, Serbia|44.787|20.457", "Zagreb, Croatia|45.815|15.982", "Ljubljana, Slovenia|46.056|14.506",
            "Kyiv, Ukraine|50.450|30.523", "Moscow, Russia|55.756|37.617", "Saint Petersburg, Russia|59.939|30.316", "Minsk, Belarus|53.904|27.562",
            "New York, USA|40.713|-74.006", "Boston, USA|42.360|-71.059", "Washington, USA|38.907|-77.037", "Philadelphia, USA|39.953|-75.165",
            "Chicago, USA|41.878|-87.630", "Detroit, USA|42.331|-83.046", "Atlanta, USA|33.749|-84.388", "Miami, USA|25.762|-80.192",
            "Dallas, USA|32.777|-96.797", "Houston, USA|29.760|-95.370", "Austin, USA|30.267|-97.743", "Denver, USA|39.739|-104.990",
            "Phoenix, USA|33.448|-112.074", "Las Vegas, USA|36.170|-115.140", "Los Angeles, USA|34.052|-118.244", "San Francisco, USA|37.775|-122.419",
            "Seattle, USA|47.606|-122.332", "Portland, USA|45.515|-122.679", "Minneapolis, USA|44.978|-93.265", "Anchorage, USA|61.218|-149.900",
            "Honolulu, USA|21.307|-157.858", "Toronto, Canada|43.653|-79.383", "Montreal, Canada|45.502|-73.567", "Vancouver, Canada|49.283|-123.121",
            "Calgary, Canada|51.045|-114.072", "Ottawa, Canada|45.421|-75.697", "Mexico City, Mexico|19.433|-99.133", "Havana, Cuba|23.113|-82.366",
            "Bogota, Colombia|4.711|-74.072", "Lima, Peru|-12.046|-77.043", "Quito, Ecuador|-0.181|-78.468", "Santiago, Chile|-33.449|-70.669",
            "Buenos Aires, Argentina|-34.604|-58.382", "Sao Paulo, Brazil|-23.551|-46.633", "Rio de Janeiro, Brazil|-22.907|-43.173", "Caracas, Venezuela|10.481|-66.904",
            "Cairo, Egypt|30.044|31.236", "Lagos, Nigeria|6.524|3.379", "Nairobi, Kenya|-1.292|36.822", "Johannesburg, South Africa|-26.204|28.047",
            "Cape Town, South Africa|-33.925|18.424", "Casablanca, Morocco|33.573|-7.590", "Accra, Ghana|5.604|-0.187", "Addis Ababa, Ethiopia|8.980|38.757",
            "Dubai, UAE|25.205|55.271", "Riyadh, Saudi Arabia|24.713|46.675", "Tel Aviv, Israel|32.085|34.782", "Tehran, Iran|35.689|51.389",
            "Karachi, Pakistan|24.861|67.010", "Delhi, India|28.704|77.102", "Mumbai, India|19.076|72.878", "Bangalore, India|12.972|77.595",
            "Dhaka, Bangladesh|23.810|90.413", "Bangkok, Thailand|13.756|100.502", "Singapore|1.352|103.820", "Kuala Lumpur, Malaysia|3.139|101.687",
            "Jakarta, Indonesia|-6.208|106.846", "Manila, Philippines|14.600|120.984", "Ho Chi Minh City, Vietnam|10.823|106.630", "Hanoi, Vietnam|21.028|105.854",
            "Hong Kong|22.320|114.169", "Taipei, Taiwan|25.033|121.565", "Shanghai, China|31.230|121.474", "Beijing, China|39.904|116.407",
            "Shenzhen, China|22.543|114.058", "Seoul, South Korea|37.566|126.978", "Tokyo, Japan|35.676|139.650", "Osaka, Japan|34.694|135.502",
            "Sydney, Australia|-33.869|151.209", "Melbourne, Australia|-37.814|144.963", "Brisbane, Australia|-27.470|153.026", "Perth, Australia|-31.950|115.860",
            "Adelaide, Australia|-34.929|138.601", "Auckland, New Zealand|-36.848|174.763", "Wellington, New Zealand|-41.287|174.776",
        };
        static List<Place> all;
        public static List<Place> All
        {
            get
            {
                if (all == null) all = Table.Select(t => t.Split('|')).Select(p => new Place { Name = p[0], Lat = double.Parse(p[1], CultureInfo.InvariantCulture), Lon = double.Parse(p[2], CultureInfo.InvariantCulture) }).ToList();
                return all;
            }
        }
        static string Plain(string s)
        {
            var d = (s ?? "").Normalize(NormalizationForm.FormD); var sb = new StringBuilder();
            foreach (var ch in d) if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
            return Regex.Replace(sb.ToString(), "[^a-z0-9]+", " ").Trim();
        }
        // null if it's neither coordinates nor a city on the list
        public static Place Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var c = Coordinates(text); if (c != null) return c;
            var t = Plain(text);
            return All.FirstOrDefault(p => Plain(p.Name) == t)
                ?? All.FirstOrDefault(p => Plain(p.Name.Split(',')[0]) == t)
                ?? All.FirstOrDefault(p => Plain(p.Name).StartsWith(t) && t.Length >= 3);
        }
        static Place Coordinates(string text)
        {
            var m = Regex.Match(text.Trim(), @"^\s*([+-]?\d+(?:[.,]\d+)?)\s*°?\s*([NnSs])?\s*[,;\s]\s*([+-]?\d+(?:[.,]\d+)?)\s*°?\s*([EeWw])?\s*$");
            if (!m.Success) return null;
            double lat, lon;
            if (!double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out lat)) return null;
            if (!double.TryParse(m.Groups[3].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out lon)) return null;
            if (m.Groups[2].Success && char.ToUpperInvariant(m.Groups[2].Value[0]) == 'S') lat = -Math.Abs(lat);
            if (m.Groups[4].Success && char.ToUpperInvariant(m.Groups[4].Value[0]) == 'W') lon = -Math.Abs(lon);
            if (lat < -90 || lat > 90 || lon < -180 || lon > 180) return null;
            return new Place { Name = lat.ToString("0.###", CultureInfo.InvariantCulture) + ", " + lon.ToString("0.###", CultureInfo.InvariantCulture), Lat = lat, Lon = lon };
        }
    }

    // the brightness curve over a day: night level, glide up around sunrise, day level, glide down around sunset
    public static class SunSchedule
    {
        // 0 = night, 1 = day (eased), at local time `t`
        public static double Daylight(DateTime t, SunTimes s, int transitionMin)
        {
            if (s == null) return 1;
            if (s.AlwaysUp) return 1;
            if (s.AlwaysDown || !s.Rise.HasValue || !s.Set.HasValue) return 0;
            double half = Math.Max(1, transitionMin) / 2.0;
            double up = (t - s.Rise.Value.AddMinutes(-half)).TotalMinutes / (2 * half);
            double down = (s.Set.Value.AddMinutes(half) - t).TotalMinutes / (2 * half);
            return FadeMath.Ease(Math.Min(Clamp01(up), Clamp01(down)));
        }
        static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        public static int LevelAt(DateTime t, SunTimes s, int day, int night, int transitionMin)
        {
            return (int)Math.Round(night + (day - night) * Daylight(t, s, transitionMin));
        }
        // when the next glide starts (sunrise - half, or sunset - half; tomorrow's sunrise if both have passed) - a brightness
        // change by hand holds until then
        public static DateTime NextGlide(DateTime t, SunTimes today, SunTimes tomorrow, int transitionMin)
        {
            double half = Math.Max(1, transitionMin) / 2.0;
            var c = new List<DateTime>();
            foreach (var s in new[] { today, tomorrow })
            {
                if (s == null) continue;
                if (s.Rise.HasValue) c.Add(s.Rise.Value.AddMinutes(-half));
                if (s.Set.HasValue) c.Add(s.Set.Value.AddMinutes(-half));
            }
            var next = c.Where(x => x > t).OrderBy(x => x).ToList();
            return next.Count > 0 ? next[0] : t.Date.AddDays(1).AddHours(6);   // polar day / night: hold until tomorrow morning
        }
        // after a game (or a long pause) the level catches up gently: at most `maxStep` per minute
        public static int StepToward(int current, int target, int maxStep)
        {
            if (current < 0) return target;
            if (Math.Abs(target - current) <= maxStep) return target;
            return current + Math.Sign(target - current) * maxStep;
        }
    }
}

using System;
using UnityEngine;

namespace Musasabi
{
    public enum Weather { Clear, Cloudy, Rain, Fog, Storm }

    /// <summary>
    /// 時刻と天候。試合ごとに種(seed)から決まるので、オンラインでも全員が同じ空を見る。
    /// 色はこのクラスだけが決め、シェーダー全体へグローバル変数で配る。
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(-60)]
    public sealed class SkyDirector : MonoBehaviour
    {
        public static SkyDirector Instance { get; private set; }

        [Range(0, 24)] public float Hour = 15.5f;
        public Weather Now = Weather.Clear;
        [Tooltip("試合中に進む時間(時間/秒)")] public float HoursPerSecond = 0.011f;
        public Light Sun;
        public Transform Clouds;

        public float Cloudiness { get; private set; }
        public float Rain { get; private set; }
        public float Night { get; private set; }
        public float WindPower { get; private set; }
        public float Fog { get; private set; }
        public event Action<float> Thunder;     // 音までの遅れ(秒)

        struct Key
        {
            public float H; public Color Zenith, Horizon, Sun, Sky, Equ, Gnd, Fog, FogSun, Shadow, CloudLit, CloudShade; public float SunI, Night, Dens;
        }
        struct Air { public float Cloud, Rain, Fog, Wind, Dim; }

        static Color C(int rgb, float k = 1f) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f).linear * k;
        static readonly Key[] Keys =
        {
            new Key { H = 0f,    Zenith = C(0x1B2F5E), Horizon = C(0x4C73A0), Sun = C(0xA9C6FF), SunI = 0.98f, Sky = C(0x688FCC, .76f), Equ = C(0x6388AE, .66f), Gnd = C(0x3E5A6E, .5f), Fog = C(0x5D86A6, .75f), FogSun = C(0x9FC4E6, .7f), Shadow = C(0x5E7FC0), CloudLit = C(0x9DB6DC, .8f), CloudShade = C(0x3C5684, .8f), Night = 1f, Dens = .0036f },
            new Key { H = 5.0f,  Zenith = C(0x35508C), Horizon = C(0xC9A3A8), Sun = C(0xFFC2A0), SunI = 1.0f, Sky = C(0x8FA6D6, .92f), Equ = C(0xC2ACB8, .78f), Gnd = C(0x5E6A66, .5f), Fog = C(0xB9AFC0, .85f), FogSun = C(0xFFC7A6), Shadow = C(0x7086C2), CloudLit = C(0xFFD2C0), CloudShade = C(0x7884B0), Night = .45f, Dens = .0046f },
            new Key { H = 6.5f,  Zenith = C(0x5B95D6), Horizon = C(0xFFE0B4), Sun = C(0xFFD39A), SunI = 1.75f, Sky = C(0x9DBCE6, .78f), Equ = C(0xE2CFA8, .62f), Gnd = C(0x8A8A5A, .5f), Fog = C(0xEBDDC0), FogSun = C(0xFFDDA0, 1.15f), Shadow = C(0x7C98CC), CloudLit = C(0xFFF0D8), CloudShade = C(0xA9A6C4), Night = 0f, Dens = .0042f },
            new Key { H = 10f,   Zenith = C(0x3E8EE0), Horizon = C(0xC4E6EE), Sun = C(0xFFF2D6), SunI = 2.10f, Sky = C(0x9CC8F0, .82f), Equ = C(0xC4DCC0, .66f), Gnd = C(0x86995A, .55f), Fog = C(0xC9E4DC), FogSun = C(0xF6F2D2), Shadow = C(0x7FA4CC), CloudLit = C(0xFFFFFF, 1.05f), CloudShade = C(0xAFC6DC), Night = 0f, Dens = .0028f },
            new Key { H = 14f,   Zenith = C(0x3A8AD8), Horizon = C(0xCFE9E0), Sun = C(0xFFEFC8), SunI = 2.10f, Sky = C(0x9CC6EC, .82f), Equ = C(0xCBDCB4, .66f), Gnd = C(0x8C9A58, .55f), Fog = C(0xCFE3C8), FogSun = C(0xFAF0C6), Shadow = C(0x7CA2C6), CloudLit = C(0xFFFFFA, 1.05f), CloudShade = C(0xB0C6D8), Night = 0f, Dens = .0028f },
            new Key { H = 16.8f, Zenith = C(0x4C8CC8), Horizon = C(0xFFE6B0), Sun = C(0xFFD18A), SunI = 2.05f, Sky = C(0x9CBCE0, .78f), Equ = C(0xE0CE9C, .64f), Gnd = C(0x9A8C52, .55f), Fog = C(0xEADDB2), FogSun = C(0xFFDC96, 1.15f), Shadow = C(0x7C94C4), CloudLit = C(0xFFF2D2), CloudShade = C(0xB4AEC2), Night = 0f, Dens = .0033f },
            new Key { H = 18.2f, Zenith = C(0x4A5CA8), Horizon = C(0xFF9E62), Sun = C(0xFF9A58), SunI = 2.05f, Sky = C(0xA6A8D8, 1.02f), Equ = C(0xE6B296, .86f), Gnd = C(0x8E7258, .72f), Fog = C(0xF0BC9C), FogSun = C(0xFFA860, 1.2f), Shadow = C(0x7678BE), CloudLit = C(0xFFC08E), CloudShade = C(0x8C6E9E), Night = .08f, Dens = .0040f },
            new Key { H = 19.6f, Zenith = C(0x2A3A78), Horizon = C(0x9A7CA8), Sun = C(0xB6B8F0), SunI = 0.98f, Sky = C(0x7C92CE, .90f), Equ = C(0x8C8CB2, .76f), Gnd = C(0x566278, .62f), Fog = C(0x7C86AE, .8f), FogSun = C(0xC49CB0, .8f), Shadow = C(0x6478BE), CloudLit = C(0xB4AED8, .85f), CloudShade = C(0x4C5488, .85f), Night = .8f, Dens = .0040f },
            new Key { H = 24f,   Zenith = C(0x1B2F5E), Horizon = C(0x4C73A0), Sun = C(0xA9C6FF), SunI = 0.98f, Sky = C(0x688FCC, .76f), Equ = C(0x6388AE, .66f), Gnd = C(0x3E5A6E, .5f), Fog = C(0x5D86A6, .75f), FogSun = C(0x9FC4E6, .7f), Shadow = C(0x5E7FC0), CloudLit = C(0x9DB6DC, .8f), CloudShade = C(0x3C5684, .8f), Night = 1f, Dens = .0036f },
        };
        static readonly Air[] Airs =
        {
            new Air { Cloud = .12f, Rain = 0f, Fog = 0f,   Wind = .30f, Dim = 0f },
            new Air { Cloud = .62f, Rain = 0f, Fog = .10f, Wind = .50f, Dim = .30f },
            new Air { Cloud = .88f, Rain = .7f, Fog = .28f, Wind = .60f, Dim = .55f },
            new Air { Cloud = .55f, Rain = 0f, Fog = 1f,   Wind = .16f, Dim = .38f },
            new Air { Cloud = 1f,   Rain = 1f, Fog = .22f, Wind = 1.35f, Dim = .66f },
        };

        Air _air = Airs[0];
        Weather _next; float _nextAt = 1e9f, _elapsed, _windYaw = 40f, _thunderIn = 6f, _flash, _clock;
        bool _running;
        System.Random _rng = new System.Random(1);

        static readonly string[] HourNames = { "真夜中", "夜明け前", "朝", "昼前", "昼下がり", "夕方", "夕焼け", "宵の口" };
        public string TimeLabel => Hour < 4f ? HourNames[0] : Hour < 6f ? HourNames[1] : Hour < 9f ? HourNames[2] : Hour < 13f ? HourNames[3] : Hour < 16f ? HourNames[4] : Hour < 17.6f ? HourNames[5] : Hour < 19.2f ? HourNames[6] : Hour < 21f ? HourNames[7] : HourNames[0];
        public string WeatherLabel => Now switch { Weather.Clear => "晴れ", Weather.Cloudy => "くもり", Weather.Rain => "雨", Weather.Fog => "霧", _ => "嵐" };

        void OnEnable() { Instance = this; Apply(0f); }
        void OnDisable() { if (Instance == this) Instance = null; }

        /// <summary>試合の開始時に呼ぶ。同じ種なら同じ時刻・天候の流れになる。</summary>
        public void Begin(int seed)
        {
            _rng = new System.Random(seed);
            float[] hours = { 6.3f, 7.5f, 10f, 13.5f, 15.8f, 17f, 17.9f, 21f };
            Hour = hours[_rng.Next(hours.Length)] + (float)_rng.NextDouble() * 0.5f;
            Now = Pick((Weather)(-1)); _air = Airs[(int)Now];
            _windYaw = (float)_rng.NextDouble() * 360f; _elapsed = 0f; _running = true;
            Schedule();
        }
        public void Set(float hour, Weather w) { Hour = hour; Now = w; _air = Airs[(int)w]; _running = false; Apply(0f); }

        Weather Pick(Weather not)
        {
            for (int i = 0; i < 8; i++)
            {
                double r = _rng.NextDouble();
                var w = r < .36 ? Weather.Clear : r < .58 ? Weather.Cloudy : r < .76 ? Weather.Rain : r < .88 ? Weather.Fog : Weather.Storm;
                if (w != not) return w;
            }
            return Weather.Clear;
        }
        void Schedule() { _next = Pick(Now); _nextAt = _elapsed + 70f + (float)_rng.NextDouble() * 50f; }

        void Update()
        {
            float dt = Application.isPlaying ? Time.deltaTime : 0f;
            if (Application.isPlaying && _running)
            {
                _elapsed += dt;
                Hour = Mathf.Repeat(Hour + HoursPerSecond * dt, 24f);
                if (_elapsed >= _nextAt) { Now = _next; Schedule(); }
                _windYaw += Mathf.Sin(_elapsed * 0.05f) * 3f * dt;
            }
            Apply(dt);
        }

        static float Mv(float a, float b, float dt) => dt <= 0f ? b : Mathf.MoveTowards(a, b, dt / 14f);

        void Apply(float dt)
        {
            var t = Airs[(int)Now];
            _air.Cloud = Mv(_air.Cloud, t.Cloud, dt); _air.Rain = Mv(_air.Rain, t.Rain, dt); _air.Fog = Mv(_air.Fog, t.Fog, dt); _air.Wind = Mv(_air.Wind, t.Wind, dt); _air.Dim = Mv(_air.Dim, t.Dim, dt);
            Cloudiness = _air.Cloud; Rain = _air.Rain; WindPower = _air.Wind; Fog = _air.Fog;
            _clock = Application.isPlaying ? Time.time : (float)(DateTime.Now.TimeOfDay.TotalSeconds % 1000.0);

            int i = 0; while (i < Keys.Length - 2 && Hour >= Keys[i + 1].H) i++;
            Key a = Keys[i], b = Keys[i + 1]; float k = Ease.InOut(Mathf.InverseLerp(a.H, b.H, Hour));
            Color M(Color x, Color y) => Color.Lerp(x, y, k);
            Night = Mathf.Lerp(a.Night, b.Night, k);
            Color zen = M(a.Zenith, b.Zenith), hor = M(a.Horizon, b.Horizon), sun = M(a.Sun, b.Sun), sky = M(a.Sky, b.Sky), equ = M(a.Equ, b.Equ), gnd = M(a.Gnd, b.Gnd), fog = M(a.Fog, b.Fog), fs = M(a.FogSun, b.FogSun), sh = M(a.Shadow, b.Shadow), cl = M(a.CloudLit, b.CloudLit), cs = M(a.CloudShade, b.CloudShade);
            float si = Mathf.Lerp(a.SunI, b.SunI, k), dens = Mathf.Lerp(a.Dens, b.Dens, k);

            // 曇るほど彩度と直射を落とし、光を空全体へ回す
            float dim = _air.Dim; Color Grey(Color c, float amt) { float l = c.r * .3f + c.g * .55f + c.b * .15f; return Color.Lerp(c, new Color(l * .93f, l * 1.0f, l * 1.06f), amt); }
            zen = Grey(zen, dim * .9f) * (1f - dim * .30f); hor = Grey(hor, dim * .8f) * (1f - dim * .26f); fog = Grey(fog, dim * .75f) * (1f - dim * .24f); fs = Color.Lerp(fs, fog, dim * .9f);
            cl = Grey(cl, dim * .8f) * (1f - dim * .34f); cs = Grey(cs, dim * .6f) * (1f - dim * .30f); sky *= 1f + dim * .16f; equ *= 1f + dim * .10f; si *= 1f - dim * .72f;

            // 雷
            if (_flash > 0f) _flash = Mathf.Max(0f, _flash - dt * 4.5f);
            if (Application.isPlaying && Now == Weather.Storm && _air.Rain > .8f && (_thunderIn -= dt) <= 0f) { _thunderIn = 7f + (float)_rng.NextDouble() * 11f; _flash = 1f; Thunder?.Invoke(0.35f + (float)_rng.NextDouble() * 1.8f); }
            float fl = _flash > .55f || (_flash > .15f && _flash < .32f) ? _flash : _flash * .25f;
            sky += new Color(.8f, .9f, 1.15f) * fl * 1.1f; zen += new Color(.5f, .6f, .8f) * fl; hor += new Color(.4f, .5f, .7f) * fl * .6f;

            // 太陽 / 月 (夜は月明かりを主光源にする)
            float ang = (Hour - 6f) / 12.6f * 180f; Vector3 sd = Quaternion.Euler(0, 52f, 0) * new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad) * .86f, -.42f).normalized;
            Vector3 md = new Vector3(-.42f, .58f, .50f).normalized; bool night = Hour < 5.3f || Hour > 18.95f;
            Vector3 dir = night ? md : new Vector3(sd.x, Mathf.Max(sd.y, .16f), sd.z).normalized;
            if (Sun) { Sun.transform.rotation = Quaternion.LookRotation(-dir); Sun.color = Color.white; Sun.intensity = si; Sun.color = sun.gamma; Sun.shadowStrength = Mathf.Lerp(1f, .55f, dim); }

            Vector3 wd = Quaternion.Euler(0, _windYaw, 0) * Vector3.forward; float gust = 1f + .35f * Mathf.Sin(_clock * .37f) + .2f * Mathf.Sin(_clock * 1.13f);
            WindField.Global = wd * (WindPower * gust * 2.1f);
            Shader.SetGlobalVector("_MsWind", new Vector4(wd.x, wd.y, wd.z, WindPower * Mathf.Lerp(.75f, 1.2f, gust * .5f)));
            float fogMul = Mathf.Lerp(1f, 3.1f, _air.Fog);
            Shader.SetGlobalVector("_MsFogColor", new Vector4(fog.r, fog.g, fog.b, .97f)); Shader.SetGlobalVector("_MsFogSun", new Vector4(fs.r, fs.g, fs.b, Mathf.Lerp(.85f, .25f, dim)));
            Shader.SetGlobalVector("_MsFogParams", new Vector4(dens * .56f * fogMul, .030f, Mathf.Lerp(26f, 6f, _air.Fog), 4f));
            Shader.SetGlobalVector("_MsShadowTint", sh); Shader.SetGlobalVector("_MsSkyAmb", sky); Shader.SetGlobalVector("_MsEquAmb", equ); Shader.SetGlobalVector("_MsGndAmb", gnd);
            Shader.SetGlobalFloat("_MsWet", Mathf.Clamp01(_air.Rain * 1.1f)); Shader.SetGlobalFloat("_MsNight", Night); Shader.SetGlobalFloat("_MsTime", _clock); Shader.SetGlobalFloat("_MsCloudiness", Cloudiness);
            Shader.SetGlobalVector("_MsZenith", zen); Shader.SetGlobalVector("_MsHorizon", hor); Shader.SetGlobalVector("_MsSunColor", sun); Shader.SetGlobalVector("_MsSunDir", sd); Shader.SetGlobalVector("_MsMoonDir", md); Shader.SetGlobalVector("_MsCloudLit", cl); Shader.SetGlobalVector("_MsCloudShade", cs);
            if (Clouds && dt > 0f) Clouds.Rotate(0, dt * (.10f + WindPower * .28f), 0);
        }
    }
}

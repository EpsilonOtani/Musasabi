using UnityEngine;
using UnityEngine.Audio;

namespace Musasabi
{
    /// <summary>効果音。並びは AudioDirector.Clips とファイル名(sfx_*)に対応する。</summary>
    public enum Sfx { Kick, Claw, Paddle, Land, LandHeavy, Leap, Launch, WingOpen, WingClose, Grab, Splash, Bounce, Bump, Throw, Pickup, Full, Deposit, DepositDone, Hit, Stun, HitConfirm, AcornDrop, AcornHitWall, Count, Go, Finish, Warning, Tick, Fanfare, ResultTick, UiMove, UiOk, Thunder }
    public enum Bgm { None, Title, Match, Final, Result }

    /// <summary>
    /// 音の司令塔。滑空の風切り音・膜のはためき・環境音は、速度や腕の開き具合・天候で連続的に変化する。
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        static AudioDirector _i;
        public AudioClip[] Clips; public AudioClip TitleBgm, MatchBgm, FinalBgm, ResultBgm;
        public AudioClip WindLoop, RushLoop, FlutterLoop, BirdsLoop, NightLoop, RainLoop, ForestWindLoop;
        public AudioMixer Mixer; public AudioMixerGroup MusicGroup, SfxGroup, AmbienceGroup, UiGroup;
        AudioSource[] _pool; int _next; AudioSource _a, _b, _ui, _wind, _rush, _flutter, _birds, _night, _rain, _forest; Bgm _now; float _fade = 1f, _duck; AudioLowPassFilter _windLp;

        void Awake()
        {
            _i = this; _pool = new AudioSource[24]; for (int i = 0; i < _pool.Length; i++) { var s = Make("sfx" + i, SfxGroup); s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 6f; s.maxDistance = 95f; s.dopplerLevel = 0.2f; _pool[i] = s; }
            _ui = Make("ui", UiGroup); _a = Make("bgmA", MusicGroup); _b = Make("bgmB", MusicGroup); _a.loop = _b.loop = true; _a.ignoreListenerPause = _b.ignoreListenerPause = true;
            _wind = Loop("wind", WindLoop, SfxGroup); _windLp = _wind.gameObject.AddComponent<AudioLowPassFilter>(); _rush = Loop("rush", RushLoop, SfxGroup); _flutter = Loop("flutter", FlutterLoop, SfxGroup); _birds = Loop("birds", BirdsLoop, AmbienceGroup); _night = Loop("night", NightLoop, AmbienceGroup); _rain = Loop("rain", RainLoop, AmbienceGroup); _forest = Loop("forest", ForestWindLoop, AmbienceGroup);
        }
        void Start() { if (SkyDirector.Instance) SkyDirector.Instance.Thunder += OnThunder; SetVolume("MusicVol", PlayerPrefs.GetFloat("vol_music", 0.8f)); SetVolume("SFXVol", PlayerPrefs.GetFloat("vol_sfx", 0.9f)); }
        void OnDestroy() { if (SkyDirector.Instance) SkyDirector.Instance.Thunder -= OnThunder; if (_i == this) _i = null; }
        void OnThunder(float delay) { if (Clip(Sfx.Thunder)) { _ui.clip = Clip(Sfx.Thunder); var s = Next(); s.spatialBlend = 0f; s.clip = Clip(Sfx.Thunder); s.volume = 0.85f; s.pitch = Random.Range(0.85f, 1.08f); s.PlayDelayed(delay); } }

        AudioSource Make(string n, AudioMixerGroup g) { var o = new GameObject(n); o.transform.SetParent(transform, false); var s = o.AddComponent<AudioSource>(); s.playOnAwake = false; s.outputAudioMixerGroup = g; return s; }
        AudioSource Loop(string n, AudioClip c, AudioMixerGroup g) { var s = Make(n, g); s.clip = c; s.loop = true; s.volume = 0f; if (c) { s.time = Random.value * c.length; s.Play(); } return s; }
        AudioClip Clip(Sfx s) => Clips != null && (int)s < Clips.Length ? Clips[(int)s] : null;
        AudioSource Next() { for (int i = 0; i < _pool.Length; i++) { _next = (_next + 1) % _pool.Length; if (!_pool[_next].isPlaying) break; } _pool[_next].spatialBlend = 1f; return _pool[_next]; }

        public static void Play(Sfx s, Vector3 at, float vol = 1f, float pitch = 1f)
        {
            if (!_i) return; var c = _i.Clip(s); if (!c) return; if (ChaseCamera.Instance && (ChaseCamera.Instance.transform.position - at).sqrMagnitude > 9025f) return;
            var a = _i.Next(); a.transform.position = at; a.clip = c; a.volume = vol; a.pitch = pitch * Random.Range(0.97f, 1.03f); a.Play();
        }
        public static void Play2D(Sfx s, float vol = 1f, float pitch = 1f) { if (!_i) return; var c = _i.Clip(s); if (!c) return; _i._ui.pitch = pitch; _i._ui.PlayOneShot(c, vol); }

        public static void Music(Bgm m, float fade = 1.2f)
        {
            if (!_i || _i._now == m) return; _i._now = m; (_i._a, _i._b) = (_i._b, _i._a); var c = m switch { Bgm.Title => _i.TitleBgm, Bgm.Match => _i.MatchBgm, Bgm.Final => _i.FinalBgm, Bgm.Result => _i.ResultBgm, _ => null };
            _i._a.clip = c; _i._a.loop = true; _i._a.volume = 0f; if (c) _i._a.Play(); _i._fadeRate = 1f / Mathf.Max(0.05f, fade); _i._fade = 0f;
        }
        float _fadeRate = 1f;
        /// <summary>音楽を一瞬引っ込めて、大事な音を前に出す</summary>
        public static void Duck(float amount, float seconds) { if (_i) { _i._duck = Mathf.Max(_i._duck, amount); _i._duckRate = amount / Mathf.Max(0.05f, seconds); } }
        float _duckRate = 1f;
        public static void SetVolume(string param, float v) { if (_i && _i.Mixer) _i.Mixer.SetFloat(param, v <= 0.001f ? -80f : Mathf.Log10(v) * 20f); }

        void Update()
        {
            float ud = Time.unscaledDeltaTime, dt = Time.deltaTime; _fade = Mathf.MoveTowards(_fade, 1f, ud * _fadeRate); _duck = Mathf.MoveTowards(_duck, 0f, ud * _duckRate); float mv = (1f - _duck) * (1f - 0.3f * _rush.volume) * (Time.timeScale == 0f ? 0.45f : 1f); _a.volume = _fade * mv * 0.8f; _b.volume = Mathf.Min(_b.volume, (1f - _fade) * mv * 0.8f); if (_fade >= 1f && _b.isPlaying) _b.Stop();
            if (dt <= 0f) return; var cam = ChaseCamera.Instance; var s = cam ? cam.Target : null; float speed = 0, open = 0, wind = 0; bool air = false; if (s && cam.CineWeight < 0.6f) { speed = s.Velocity.magnitude; air = s.State == MoveState.Air || s.State == MoveState.Vine; open = s.State == MoveState.Air ? s.Arms.Spread : 0f; if (s.IsOwner) wind = s.Motor.WindStrength; }
            // 風切り音: 広げた腕では低く太い風、閉じると高く細い風
            float q = Mathf.InverseLerp(6f, 48f, speed) * (air ? 1f : 0.35f); float w = Mathf.Pow(q, 0.62f); Mv(_wind, w * (0.5f + 0.5f * open) * 1.05f + wind * 0.35f, 0.72f + q * 0.6f, 6f); _windLp.cutoffFrequency = Mathf.Lerp(_windLp.cutoffFrequency, 500f + q * 6500f + (1f - open) * q * 7000f, Ease.Damp(6f, dt)); Mv(_rush, Mathf.Pow(Mathf.InverseLerp(17f, 52f, speed), 0.8f) * (air ? 1f - open * 0.45f : 0f), 0.8f + q * 0.6f, 5f); Mv(_flutter, open * Mathf.Pow(Mathf.InverseLerp(9f, 38f, speed), 0.7f) * 0.8f, 0.75f + q * 0.7f, 9f);
            var sky = SkyDirector.Instance; if (!sky || !cam) return; float high = Mathf.InverseLerp(35f, 110f, cam.transform.position.y);
            Mv(_birds, (1f - sky.Night) * (1f - sky.Rain) * (1f - high * 0.6f) * 0.5f, 1f, 1f); Mv(_night, sky.Night * (1f - sky.Rain * 0.8f) * (1f - high * 0.7f) * 0.5f, 1f, 1f); Mv(_rain, sky.Rain * 0.7f, 1f, 1.2f); Mv(_forest, 0.16f + sky.WindPower * 0.36f + high * 0.2f, 0.92f + sky.WindPower * 0.12f, 1.2f);
            void Mv(AudioSource a, float v, float p, float r) { a.volume = Mathf.Lerp(a.volume, v, Ease.Damp(r, dt)); a.pitch = Mathf.Lerp(a.pitch, p, Ease.Damp(r, dt)); }
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Musasabi
{
    public enum UiScreen { None, Title, Online, Lobby, Help, Settings, Pause, Result }

    /// <summary>画面の切り替えとメニュー操作。見た目の部品は UiBuilder がシーンに作り、ここから参照する。</summary>
    [DefaultExecutionOrder(20)]
    public sealed class GameUi : MonoBehaviour
    {
        public static GameUi Instance { get; private set; }
        [Serializable] public sealed class Page { public UiScreen Id; public CanvasGroup Group; public Selectable First; }
        public Page[] Pages; public CanvasGroup Fade; public Hud Hud;
        public RectTransform Logo; public TMP_Text TitleSub;
        public Button Solo, Online, Help, Settings, Quit, HelpBack, SettingsBack, OnlineBack, HostDirect, JoinDirect, HostEos, JoinEos, LobbyStart, LobbyBack, Resume, PauseSettings, PauseTitle, Again, ToTitle;
        public Slider Music, Sfx, Vibration, CameraShake; public TMP_InputField NameField, Address, EosCode; public TMP_Text OnlineStatus, LobbyList, LobbyHint, EosStatus;
        public UiScreen Now { get; private set; } = UiScreen.None;
        readonly Stack<UiScreen> _back = new Stack<UiScreen>(); float _fade = 1f, _fadeTo = 1f, _fadeRate = 3f; float _t;

        void Awake() { Instance = this; foreach (var p in Pages) { p.Group.alpha = 0; p.Group.interactable = p.Group.blocksRaycasts = false; p.Group.gameObject.SetActive(false); } Fade.alpha = 1; Fade.gameObject.SetActive(true); }
        void OnDestroy() { if (Instance == this) Instance = null; }
        void Start()
        {
            var d = MatchDirector.Instance;
            On(Solo, d.StartSolo); On(Online, () => { Show(UiScreen.Online, true); RefreshOnline(); }); On(Help, () => Show(UiScreen.Help, true)); On(Settings, () => Show(UiScreen.Settings, true)); On(Quit, d.QuitGame);
            On(HelpBack, Back); On(SettingsBack, Back); On(OnlineBack, Back); On(PauseSettings, () => Show(UiScreen.Settings, true)); On(Resume, d.Resume); On(PauseTitle, d.GoTitle); On(Again, d.Again); On(ToTitle, d.GoTitle); On(LobbyBack, d.GoTitle); On(LobbyStart, d.LobbyBegin);
            On(HostDirect, () => d.HostDirect(NameField.text)); On(JoinDirect, () => d.JoinDirect(NameField.text, Address.text)); On(HostEos, () => d.HostEos(NameField.text)); On(JoinEos, () => d.JoinEos(NameField.text, EosCode.text));
            Bind(Music, "vol_music", .8f, v => AudioDirector.SetVolume("MusicVol", v)); Bind(Sfx, "vol_sfx", .9f, v => AudioDirector.SetVolume("SFXVol", v)); Bind(Vibration, "vibration", 1f, v => Rumble.Strength = v); Bind(CameraShake, "camshake", 1f, v => ChaseCamera.ShakeScale = v); NameField.text = PlayerPrefs.GetString("name", "");
        }
        static void On(Button b, Action a) { if (b) b.onClick.AddListener(() => { AudioDirector.Play2D(Sfx_Ok, .8f); a(); }); }
        const Musasabi.Sfx Sfx_Ok = Musasabi.Sfx.UiOk;
        static void Bind(Slider s, string key, float def, Action<float> set) { s.SetValueWithoutNotify(PlayerPrefs.GetFloat(key, def)); set(s.value); s.onValueChanged.AddListener(v => { PlayerPrefs.SetFloat(key, v); set(v); }); }

        public void Show(UiScreen s, bool push = false)
        {
            if (push) _back.Push(Now); else _back.Clear(); Now = s; foreach (var p in Pages) if (p.Id == s) { p.Group.gameObject.SetActive(true); p.Group.interactable = p.Group.blocksRaycasts = true; StartCoroutine(Select(p.First)); } else p.Group.interactable = p.Group.blocksRaycasts = false; _t = 0f;
        }
        public void Back() { if (_back.Count > 0) { var s = _back.Pop(); var keep = new Stack<UiScreen>(new Stack<UiScreen>(_back)); Show(s); foreach (var k in keep) _back.Push(k); } }
        IEnumerator Select(Selectable s) { yield return null; if (s && EventSystem.current) { EventSystem.current.SetSelectedGameObject(null); s.Select(); } }
        public void FadeTo(float a, float seconds) { _fadeTo = a; _fadeRate = 1f / Mathf.Max(.05f, seconds); }
        public bool Fading => !Mathf.Approximately(_fade, _fadeTo);
        public void RefreshOnline() { var o = Session.Online; bool ok = o != null && o.Ready; HostEos.interactable = JoinEos.interactable = ok; EosStatus.text = o == null ? "EOS は未設定です（NETWORKING.md の手順で使えます）" : o.Status; }

        void Update()
        {
            float dt = Time.unscaledDeltaTime; _t += dt; _fade = Mathf.MoveTowards(_fade, _fadeTo, dt * _fadeRate); Fade.alpha = Ease.InOut(_fade); Fade.blocksRaycasts = _fade > .5f;
            foreach (var p in Pages) { float to = p.Id == Now ? 1f : 0f; p.Group.alpha = Mathf.MoveTowards(p.Group.alpha, to, dt * 6f); if (to == 0f && p.Group.alpha <= 0f && p.Group.gameObject.activeSelf) p.Group.gameObject.SetActive(false); if (to > 0f) ((RectTransform)p.Group.transform).anchoredPosition = new Vector2(0, Mathf.Lerp(-26f, 0f, Ease.OutCubic(_t * 4f))); }
            if (Now == UiScreen.Title) { float s = Ease.OutBack(Mathf.Clamp01(_t * 1.5f)); Logo.localScale = Vector3.one * (s * (1f + Mathf.Sin(Time.unscaledTime * 1.6f) * .012f)); Logo.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.unscaledTime * 1.1f) * .9f); }
            // マウスで選択が外れても、スティックを倒せば戻る
            var es = EventSystem.current; if (es && !es.currentSelectedGameObject && Now != UiScreen.None && Gamepad.current != null && Gamepad.current.leftStick.ReadValue().sqrMagnitude > .3f) foreach (var p in Pages) if (p.Id == Now && p.First) p.First.Select();
            bool cancel = (Gamepad.current?.buttonEast.wasPressedThisFrame ?? false) || (Keyboard.current?.escapeKey.wasPressedThisFrame ?? false); if (cancel && _back.Count > 0) { AudioDirector.Play2D(Sfx_Ok, .5f, .8f); Back(); }
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Musasabi
{
    /// <summary>試合中の表示。順位・残り時間・持っているどんぐり・巣の方向・腕の向き・合図。</summary>
    [DefaultExecutionOrder(65)]
    public sealed class Hud : MonoBehaviour
    {
        [Serializable] public sealed class Row { public RectTransform Root; public Image Body; public TMP_Text Rank, Name, Count, Carry; }
        public CanvasGroup Group; public RectTransform Canvas;
        public Row[] Rows; public TMP_Text Timer, SkyText; public RectTransform TimerBox; public RawImage SkyIcon; public Image TimerBody;
        public RawImage[] Slots; public TMP_Text Full; public RectTransform KnobL, KnobR; public Image ThrowPill; public TMP_Text ThrowText; public TMP_Text Speed, Altitude;
        public RectTransform Nest, NestArrow, Reticle; public TMP_Text NestDistance; public Image NestBody, ReticleImage; public CanvasGroup NestGroup;
        public TMP_Text Big, Sub; public RectTransform Band; public TMP_Text Feed; public CanvasGroup HintBox; public TMP_Text Hint;
        public CanvasGroup Card; public TMP_Text CardTitle, CardSky; public RawImage CardIconA, CardIconB; public CanvasGroup Plate; public TMP_Text PlateName, PlateRole; public Image PlateBody;
        public RectTransform[] ResultTags; public TMP_Text[] ResultNames, ResultCounts; public Image[] ResultBodies; public TMP_Text WinnerText; public CanvasGroup WinnerGroup; public RectTransform BoardRoot; public Row[] BoardRows; public TMP_Text BoardStats;
        [NonSerialized] public bool Visible;
        readonly float[] _slotPop = new float[8]; float _bigT = 99f, _bigDur = 1f, _lock, _hintT; int _carry, _lastSec = -1; Squirrel _bound; readonly List<(string s, float t)> _feed = new List<(string, float)>(); readonly float[] _rowY = new float[4]; readonly int[] _kick = new int[4]; int _did; string _hintNow = "";
        public static readonly Rect[] Icon = new Rect[9];
        static Hud() { for (int i = 0; i < 9; i++) Icon[i] = new Rect((i % 3) / 3f, (2 - i / 3) / 3f, 1 / 3f, 1 / 3f); }

        void OnEnable() { for (int i = 0; i < 4; i++) _rowY[i] = -i * 58f; }
        public static int WeatherIcon(SkyDirector s) => s.Now switch { Weather.Clear => s.Night > .5f ? 4 : 3, Weather.Cloudy => 5, Weather.Rain => 6, Weather.Fog => 7, _ => 8 };

        public void ShowBig(string text, Color c, float dur, string sub = "") { Big.text = text; Big.color = c; Sub.text = sub; _bigT = 0f; _bigDur = dur; }
        public void AddFeed(string s) { _feed.Add((s, Time.time)); if (_feed.Count > 4) _feed.RemoveAt(0); }

        void Bind(Squirrel s)
        {
            if (_bound) { _bound.CarryChanged -= OnCarry; } _bound = s; if (s) { s.CarryChanged += OnCarry; _carry = s.Carry; }
        }
        void OnCarry(int a, int b) { if (b > a) for (int i = a; i < b && i < 8; i++) _slotPop[i] = 1f; _carry = b; }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime; var m = MatchManager.Instance; var me = Squirrel.Local; if (me != _bound) Bind(me); Group.alpha = Mathf.MoveTowards(Group.alpha, Visible ? 1f : 0f, dt * 4f);
            // 中央の大きな合図
            _bigT += dt; float bk = _bigT / _bigDur; Big.gameObject.SetActive(bk < 1f); Sub.gameObject.SetActive(bk < 1f && Sub.text.Length > 0); if (bk < 1f) { float inn = Ease.OutBack(Mathf.Clamp01(_bigT * 5.5f)), outt = Mathf.Clamp01((1f - bk) * _bigDur * 5f); Big.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.9f, 1f, inn) * Mathf.Lerp(1.12f, 1f, outt); Big.alpha = Mathf.Clamp01(_bigT * 9f) * outt; Sub.alpha = Big.alpha; }
            if (!m || !me || Group.alpha <= 0f) return; var sky = SkyDirector.Instance; var cam = ChaseCamera.Instance;

            // 残り時間
            int sec = Mathf.CeilToInt(m.TimeLeft); if (sec != _lastSec) { _lastSec = sec; Timer.text = $"{sec / 60}:{sec % 60:00}"; if (m.Current == Phase.Playing && sec <= 10 && sec > 0) { AudioDirector.Play2D(Sfx.Tick, .8f, sec <= 3 ? 1.3f : 1f); } if (sec == 30 && m.Current == Phase.Playing) { ShowBig("のこり 30秒", Palette.Danger, 1.6f); AudioDirector.Play2D(Sfx.Warning, .8f); } }
            bool hurry = m.Current == Phase.Playing && sec <= 30; TimerBody.color = hurry ? Color.Lerp(Palette.Cream, Palette.Danger, .5f + .5f * Mathf.Sin(Time.unscaledTime * 7f)) : Palette.Cream; TimerBox.localScale = Vector3.one * (hurry ? 1f + .06f * Mathf.Exp(-4f * (1f - m.TimeLeft % 1f)) : 1f);
            if (sky) { SkyText.text = $"{sky.TimeLabel}・{sky.WeatherLabel}"; SkyIcon.uvRect = Icon[WeatherIcon(sky)]; }

            // 順位 (納めた数で滑らかに入れ替わる)
            var rank = MatchManager.Ranking();
            for (int i = 0; i < rank.Count && i < 4; i++)
            {
                var s = rank[i]; var r = Rows[s.Slot & 3]; _rowY[s.Slot & 3] = Mathf.Lerp(_rowY[s.Slot & 3], -i * 58f, Ease.Damp(9f, dt)); bool mine = s == me; r.Root.anchoredPosition = new Vector2(mine ? 14 : 0, _rowY[s.Slot & 3]); r.Rank.text = (i + 1).ToString(); if (r.Name.text != s.DisplayName) r.Name.text = s.DisplayName; string c = s.Banked.ToString(); if (r.Count.text != c) { r.Count.text = c; _kick[s.Slot & 3] = 10; } r.Carry.text = s.Carry > 0 ? "+" + s.Carry : ""; r.Body.color = s.TeamColor; float k = _kick[s.Slot & 3] > 0 ? _kick[s.Slot & 3]-- / 10f : 0f; r.Count.rectTransform.localScale = Vector3.one * (1f + k * .5f); r.Root.localScale = Vector3.one * (mine ? 1.06f : 1f);
            }

            // 持ち物
            for (int i = 0; i < 8; i++) { _slotPop[i] = Mathf.MoveTowards(_slotPop[i], 0f, dt * 2.6f); bool on = i < _carry; Slots[i].color = on ? Color.white : new Color(1f, .95f, .85f, .20f); float w = _carry >= 8 ? Mathf.Sin(Time.unscaledTime * 7f - i * .6f) * .07f : 0f; Slots[i].rectTransform.localScale = Vector3.one * (on ? 1f + Mathf.Sin(_slotPop[i] * Mathf.PI) * .55f + w : .84f); }
            Full.alpha = Mathf.Lerp(Full.alpha, _carry >= 8 ? 1f : 0f, Ease.Damp(10f, dt)); Full.rectTransform.localScale = Vector3.one * (1f + .05f * Mathf.Sin(Time.unscaledTime * 6f));

            // 腕と速さ
            KnobL.anchoredPosition = me.Arms.Left * 42f; KnobR.anchoredPosition = me.Arms.Right * 42f; Speed.text = Mathf.RoundToInt(me.Velocity.magnitude * 3.6f).ToString(); float alt = me.transform.position.y; if (Physics.Raycast(me.transform.position, Vector3.down, out var gh, 250f, SquirrelMotor.SolidMask, QueryTriggerInteraction.Ignore)) alt = gh.distance - .5f; else alt = me.transform.position.y; Altitude.text = $"高さ {Mathf.Max(0, Mathf.RoundToInt(alt))} m";
            float sk = Mathf.InverseLerp(40f, 170f, me.Velocity.magnitude * 3.6f); Speed.color = Color.Lerp(Palette.Cream, Palette.Accent, sk); Speed.rectTransform.localScale = Vector3.one * (1f + sk * .16f);

            var c0 = cam.Cam; Marker(me, c0, dt); Aim(me, c0, dt);
            for (int i = _feed.Count - 1; i >= 0; i--) if (Time.time - _feed[i].t > 4.5f) _feed.RemoveAt(i); string ft = ""; foreach (var f in _feed) ft += f.s + "\n"; if (Feed.text != ft) Feed.text = ft; Hints(me, m, dt);
        }

        Vector2 ToCanvas(Vector3 sp) => new Vector2(sp.x / Screen.width * Canvas.rect.width, sp.y / Screen.height * Canvas.rect.height) - Canvas.rect.size * .5f;
        void Marker(Squirrel me, Camera cam, float dt)
        {
            Vector3 w = me.NestPos + Vector3.up * 5f; float d = Vector3.Distance(me.transform.position, me.NestPos); Vector3 v = cam.WorldToViewportPoint(w); bool back = v.z < 0f; if (back) v = new Vector3(1f - v.x, 1f - v.y, 1f); Vector2 half = Canvas.rect.size * .5f, p = new Vector2((v.x - .5f) * Canvas.rect.width, (v.y - .5f) * Canvas.rect.height); if (back) { p.y = -Mathf.Abs(p.y) - 1f; p = p.normalized * 3000f; }
            Vector2 lim = new Vector2(half.x - 110f, half.y - 215f); float over = Mathf.Max(Mathf.Abs(p.x) / lim.x, Mathf.Abs(p.y) / lim.y); bool edge = over > 1f; if (edge) p /= over; Nest.anchoredPosition = Vector2.Lerp(Nest.anchoredPosition, p, back || edge ? Ease.Damp(14f, dt) : 1f);
            NestArrow.gameObject.SetActive(edge); if (edge) NestArrow.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg - 90f); NestDistance.text = $"{Mathf.RoundToInt(d)}m"; NestBody.color = me.TeamColor; float want = d < 16f ? 0f : me.Carry > 0 ? 1f : .5f; NestGroup.alpha = Mathf.Lerp(NestGroup.alpha, want, Ease.Damp(8f, dt)); Nest.localScale = Vector3.one * (me.Carry >= 8 ? 1.12f + .08f * Mathf.Sin(Time.unscaledTime * 7f) : .9f + me.Carry * .02f);
        }
        void Aim(Squirrel me, Camera cam, float dt)
        {
            var t = me.Carry > 0 && me.State != MoveState.Stun ? me.AimAssist(me.transform.position, cam.transform.forward, 24f, 70f) : null; _lock = Mathf.MoveTowards(_lock, t ? 1f : 0f, dt * 6f); if (t) { Vector3 sp = cam.WorldToScreenPoint(t.transform.position + Vector3.up * .3f); if (sp.z > 0f) Reticle.anchoredPosition = ToCanvas(sp); ReticleImage.color = Color.Lerp(Palette.Cream, Palette.Danger, _lock); }
            Reticle.gameObject.SetActive(_lock > .01f); Reticle.localScale = Vector3.one * Mathf.Lerp(2.2f, 1f, Ease.OutCubic(_lock)); Reticle.localRotation = Quaternion.Euler(0, 0, Time.unscaledTime * 80f); bool can = me.Carry > 0; ThrowPill.color = t ? Palette.Danger : can ? Palette.Accent : new Color(.25f, .2f, .16f, .55f); ThrowText.color = can ? Palette.Ink : Palette.Cream.A(.6f);
        }

        /// <summary>まだやっていない操作だけを、必要な場面で教える</summary>
        void Hints(Squirrel me, MatchManager m, float dt)
        {
            string h = ""; if (m.Current == Phase.Playing)
            {
                bool air = me.State == MoveState.Air; if (me.State == MoveState.Ground && me.Velocity.magnitude > 11f) _did |= 1; if (air && me.Arms.Spread > .7f && me.Velocity.magnitude > 14f) _hintT += dt; if (_hintT > 2.5f) _did |= 2; if (air && Mathf.Abs(me.Arms.Bank) > .6f) _did |= 4; if (me.State == MoveState.Climb) _did |= 8; if (me.StatHint > 0) _did |= 16; if (me.Banked > 0) _did |= 32;
                if ((_did & 1) == 0 && me.State == MoveState.Ground) h = "左右のスティックを <color=#FFB52E>手前へはじいて</color> 地面をける"; else if (me.State == MoveState.Climb && (_did & 64) == 0) { h = "手前へはじいて登る　<color=#FFB52E>両方を前へ</color> はじくと飛び出す"; } else if ((_did & 2) == 0 && air) h = "左右を <color=#FFB52E>外へ</color> 倒すと 膜を広げて滑空"; else if ((_did & 4) == 0 && air) h = "左を前・右を後ろで <color=#FFB52E>右旋回</color>　逆で左旋回"; else if ((_did & 16) == 0 && _lock > .9f) h = "<color=#FFB52E>ZR</color> で どんぐりを投げつける"; else if ((_did & 32) == 0 && me.Carry >= 4) h = "どんぐりを <color=#FFB52E>自分の巣</color> へ持ち帰ろう"; else if ((_did & 8) == 0 && me.State == MoveState.Ground && m.PhaseTime > 25f) h = "木にぶつかると <color=#FFB52E>しがみつく</color>　高い所から飛ぼう";
                if (me.State == MoveState.Climb && m.PhaseTime > 60f) _did |= 64;
            }
            if (h.Length > 0 && h != _hintNow) { _hintNow = h; Hint.text = h; } HintBox.alpha = Mathf.MoveTowards(HintBox.alpha, h.Length > 0 ? 1f : 0f, dt * 3.5f);
        }

        public IEnumerator ShowCard(string title, SkyDirector s, float hold) { CardTitle.text = title; CardSky.text = $"きょうの空　{s.TimeLabel}・{s.WeatherLabel}"; CardIconA.uvRect = Icon[s.Night > .5f ? 4 : 3]; CardIconB.uvRect = Icon[WeatherIcon(s)]; CardIconB.gameObject.SetActive(WeatherIcon(s) != 3 && WeatherIcon(s) != 4); var r = (RectTransform)Card.transform; yield return Ease.Tween(.55f, k => { Card.alpha = Mathf.Clamp01(k * 1.5f); r.localScale = new Vector3(1f, Mathf.Clamp01(k), 1f); }, Ease.OutBack); yield return new WaitForSecondsRealtime(hold); yield return Ease.Tween(.3f, k => Card.alpha = 1f - k, Ease.InOut); }
        public IEnumerator ShowPlate(Squirrel s, bool me, float hold) { PlateName.text = s.DisplayName; PlateRole.text = me ? (s.DisplayName == "あなた" ? "プレイヤー" : "あなた") : s.IsNpc ? "森のライバル" : "プレイヤー"; PlateBody.color = s.TeamColor; var r = (RectTransform)Plate.transform; float y = r.anchoredPosition.y; yield return Ease.Tween(.26f, k => { Plate.alpha = k; r.anchoredPosition = new Vector2(Mathf.LerpUnclamped(-700f, 0f, k), y); }, Ease.OutBack); yield return new WaitForSecondsRealtime(hold); yield return Ease.Tween(.14f, k => { Plate.alpha = 1f - k; r.anchoredPosition = new Vector2(Mathf.Lerp(0f, 500f, k), y); }, Ease.InCubic); }
        public void HideIntro() { Card.alpha = 0; Plate.alpha = 0; }
        public void PlaceTag(int i, Vector3 world, Camera cam, bool on) { ResultTags[i].gameObject.SetActive(on); if (!on) return; Vector3 sp = cam.WorldToScreenPoint(world); ResultTags[i].anchoredPosition = ToCanvas(sp); }
    }
}

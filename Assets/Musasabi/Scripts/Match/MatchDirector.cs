using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Musasabi
{
    /// <summary>
    /// 画面側の進行役。タイトル → 開始演出 → 試合 → 終了 → 結果発表 を、MatchManager の段階に合わせて演出する。
    /// </summary>
    [DefaultExecutionOrder(40)]
    public sealed class MatchDirector : MonoBehaviour
    {
        public static MatchDirector Instance { get; private set; }
        GameUi Ui => GameUi.Instance; Hud H => Ui.Hud; ChaseCamera Cam => ChaseCamera.Instance; MapInfo Map => MapInfo.Instance; MatchManager M => MatchManager.Instance;
        bool _title, _hooked, _busy, _paused, _online; Coroutine _run; readonly List<Transform> _pile = new List<Transform>(); float _orbit; int _lastLobby = -1;

        void Awake() { Instance = this; Time.timeScale = 1f; Application.targetFrameRate = 120; }
        void OnDestroy() { if (Instance == this) Instance = null; }
        IEnumerator Start() { yield return null; Session.Instance.Disconnected += OnDisconnected; EnterTitle(); }
        void OnDisconnected(string why) { Pending = why; GoTitle(); }
        static string Pending;

        // ------------------------------------------------------------ タイトル
        void EnterTitle()
        {
            _title = true; _orbit = 0f; SkyDirector.Instance.Set(16.4f, Weather.Clear); Cam.CineWeight = 1f; Ui.Show(UiScreen.Title); Ui.FadeTo(0f, 1.1f); AudioDirector.Music(Bgm.Title, .8f); H.Visible = false; if (!string.IsNullOrEmpty(Pending)) { Ui.TitleSub.text = Pending; Ui.TitleSub.color = Palette.Accent; Pending = null; }
        }
        public void QuitGame() { PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        public void StartSolo() { if (!_busy && _title) StartCoroutine(Begin(() => { Session.Instance.LocalName = Name(""); return Session.Instance.StartOffline(); }, true)); }
        static string Name(string n) { n = string.IsNullOrWhiteSpace(n) ? PlayerPrefs.GetString("name", "") : n; if (!string.IsNullOrWhiteSpace(n)) PlayerPrefs.SetString("name", n); return string.IsNullOrWhiteSpace(n) ? "あなた" : n; }

        IEnumerator Begin(System.Func<bool> start, bool solo)
        {
            _busy = true; _online = !solo; Pending = null; Ui.FadeTo(1f, .45f); yield return new WaitForSecondsRealtime(.5f); if (!start()) { _busy = false; Pending = "開始できませんでした"; EnterTitle(); yield break; }
            float t = 0f; while ((!M || !M.IsSpawned) && t < 12f && Pending == null /* 断られたらすぐ戻る */) { t += Time.unscaledDeltaTime; yield return null; } if (!M || !M.IsSpawned) { _busy = false; Pending ??= "接続できませんでした"; GoTitle(); yield break; }
            if (!_hooked) { _hooked = true; M.PhaseChanged += OnPhase; M.HitHappened += OnHit; M.ShowerStarted += OnShower; } _title = false; _busy = false;
            if (solo) { Ui.Show(UiScreen.None); M.ServerStart(); } else { Ui.Show(UiScreen.Lobby); Ui.FadeTo(0f, .5f); _title = true; if (M.Current != Phase.Lobby) OnPhase(M.Current); }
        }

        // ------------------------------------------------------------ オンライン
        public void HostDirect(string name) { if (!_busy) StartCoroutine(Begin(() => { Session.Instance.LocalName = Name(name); return Session.Instance.HostDirect(7777); }, false)); }
        public void JoinDirect(string name, string ip) { if (!_busy) StartCoroutine(Begin(() => { Session.Instance.LocalName = Name(name); return Session.Instance.JoinDirect(string.IsNullOrWhiteSpace(ip) ? "127.0.0.1" : ip.Trim(), 7777); }, false)); }
        public void HostEos(string name) { var o = Session.Online; if (o == null || _busy) return; Session.Instance.LocalName = Name(name); Ui.EosStatus.text = "部屋を作っています…"; o.Host((ok, msg) => { if (ok) StartCoroutine(Begin(() => true, false)); else Ui.EosStatus.text = msg; }); }
        public void JoinEos(string name, string code) { var o = Session.Online; if (o == null || _busy) return; Session.Instance.LocalName = Name(name); Ui.EosStatus.text = "部屋をさがしています…"; o.Join(code, (ok, msg) => { if (ok) StartCoroutine(Begin(() => true, false)); else Ui.EosStatus.text = msg; }); }
        public void LobbyBegin() { if (M && M.IsServer && M.Current == Phase.Lobby) M.ServerStart(); }
        /// <summary>同じネットワークの人に伝える番号(画面に出すだけで、どこにも送らない)</summary>
        static string LocalIp() { try { foreach (var a in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName())) if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a)) return a.ToString(); } catch (System.Exception) { } return "127.0.0.1"; }
        void LobbyTick()
        {
            if (Ui.Now != UiScreen.Lobby || !M || !M.IsSpawned) return; bool host = M.IsServer; Ui.LobbyStart.gameObject.SetActive(host); int n = host ? Session.Instance.PlayerCount : -1; if (n == _lastLobby) return; _lastLobby = n;
            string code = Session.Online?.RoomCode ?? "", where = code.Length > 0 ? $"部屋コード　<color=#FFB52E>{code}</color>\n" : host ? $"このパソコンの番号　<color=#FFB52E>{LocalIp()}</color>\n" : ""; Ui.LobbyHint.text = where + (host ? "空いた枠には森のライバルが入ります" : "ホストが始めるのを待っています"); Ui.LobbyList.text = host ? $"参加者　<color=#FFB52E>{n}</color> / 4" : "接続できました";
        }

        // ------------------------------------------------------------ 段階ごとの演出
        void OnPhase(Phase p)
        {
            if (_run != null) StopCoroutine(_run); H.HideIntro(); if (p != Phase.Result) ClearResult();
            switch (p) { case Phase.Intro: _run = StartCoroutine(Intro()); break; case Phase.Countdown: _run = StartCoroutine(Countdown()); break; case Phase.Playing: _run = StartCoroutine(Playing()); break; case Phase.Finish: _run = StartCoroutine(Finish()); break; case Phase.Result: _run = StartCoroutine(Result()); break; }
        }
        void OnHit(int by, int victim) { Squirrel a = Slot(by), b = Slot(victim); if (!a || !b) return; H.AddFeed($"<color=#{ColorUtility.ToHtmlStringRGB(Color.Lerp(a.TeamColor, Color.white, .25f))}>{a.DisplayName}</color> が <color=#{ColorUtility.ToHtmlStringRGB(Color.Lerp(b.TeamColor, Color.white, .25f))}>{b.DisplayName}</color> に命中！"); if (Squirrel.Local && Squirrel.Local.Slot == by) H.ShowBig("めいちゅう！", Palette.Accent, .9f); }
        void OnShower(bool final) { H.ShowBig("どんぐり日和！", Palette.Accent, 2.4f, "巨木のまわりに どんぐりが降ってくる"); AudioDirector.Play2D(Sfx.Warning, .9f, 1.2f); if (final) AudioDirector.Music(Bgm.Final, .6f); }
        static Squirrel Slot(int i) { foreach (var s in Squirrel.All) if (s.Slot == i) return s; return null; }
        static float Smooth(float t) => Ease.InOut(t);
        void Cine(Vector3 pos, Vector3 look, float fov) { if (Physics.Raycast(pos + Vector3.up * 40f, Vector3.down, out var h, 80f, LayerMask.GetMask("Terrain")) && pos.y < h.point.y + .7f) pos.y = h.point.y + .7f; Cam.CinePos = pos; Cam.CineRot = Quaternion.LookRotation(look - pos); Cam.CineFov = fov; Cam.SetFocus(Vector3.Distance(pos, look)); }
        void Poses(PoseMode m) { foreach (var s in Squirrel.All) s.Visual.Mode = m; }

        IEnumerator WaitSquirrels() { float t = 0; while ((Squirrel.All.Count < 4 || !Squirrel.Local) && (t += Time.unscaledDeltaTime) < 4f) yield return null; }

        IEnumerator Intro()
        {
            _title = false; Ui.Show(UiScreen.None); H.Visible = false; yield return WaitSquirrels(); SkyDirector.Instance.Begin(M.Seed); var sky = SkyDirector.Instance; Poses(PoseMode.Stand); Cam.CineWeight = 1f; var me = Squirrel.Local; if (me) Cam.Follow(me, true); AudioDirector.Music(Bgm.None, .8f); AudioDirector.Play2D(Sfx.Fanfare, .85f);

            // 1. 滝から川をなめて巨木へ
            Vector3 tree = Map.GiantTree; Vector3[] path = { new Vector3(-8, 74, 318), new Vector3(4, 62, 262), new Vector3(40, 62, 196), new Vector3(52, 60, 142) }; Ui.FadeTo(0f, .5f); StartCoroutine(H.ShowCard("どんぐり滑空合戦", sky, 2.3f));
            for (float t = M.PhaseTime; t < 3.9f; t = M.PhaseTime) { float k = Smooth(t / 3.9f), n = k * (path.Length - 1); int i = Mathf.Min((int)n, path.Length - 2); Vector3 p = CatmullRom(path, i, n - i); Cine(p, Vector3.Lerp(new Vector3(20, 20, 180), tree + Vector3.up * 52f, Smooth(k * 1.25f)), Mathf.Lerp(64f, 50f, k)); yield return null; }

            // 2. 選手紹介。自分は最後
            var order = new List<Squirrel>(Squirrel.All); order.Sort((a, b) => (a == me ? 9 : a.Slot).CompareTo(b == me ? 9 : b.Slot)); int idx = 0;
            foreach (var s in order)
            {
                if (!s) continue;   // 紹介の途中で抜けた人
                bool mine = s == me; float start = 3.9f + idx * 1.0f, end = start + (mine ? 1.4f : 1.0f); s.Visual.Mode = PoseMode.Cheer; AudioDirector.Play2D(Sfx.WingOpen, .7f, .9f + idx * .08f); if (mine) StartCoroutine(H.ShowPlate(s, true, .9f)); else StartCoroutine(H.ShowPlate(s, false, .52f)); Vector3 c = s.transform.position; Quaternion q = Quaternion.Euler(0, s.transform.eulerAngles.y, 0); float side = idx % 2 == 0 ? 1f : -1f;
                while (M.PhaseTime < end) { float k = (M.PhaseTime - start) / (end - start); Cine(c + q * new Vector3(side * Mathf.Lerp(1.7f, .9f, k), Mathf.Lerp(.25f, .65f, k), Mathf.Lerp(3.9f, 3.1f, Ease.OutCubic(k))), c + Vector3.up * .38f + q * new Vector3(-side * .35f, 0, 0), Mathf.Lerp(44f, 38f, k)); yield return null; } idx++;
            }
            // 3. 自分の背中へ回り込んで、追従カメラにつなぐ
            Poses(PoseMode.Stand); if (me)
            {
                Vector3 c = me.transform.position; Quaternion q = Quaternion.Euler(0, me.transform.eulerAngles.y, 0); float s0 = M.PhaseTime, s1 = MatchManager.IntroLength - .25f; while (M.PhaseTime < s1) { float k = Smooth(Mathf.InverseLerp(s0, s1, M.PhaseTime)); float a = Mathf.Lerp(28f, 180f, k), r = Mathf.Lerp(3.4f, 10f, Mathf.Sin(k * Mathf.PI) * .4f + k * .6f); Vector3 p = c + q * Quaternion.Euler(0, a, 0) * Vector3.forward * r + Vector3.up * Mathf.Lerp(.8f, 4.2f, k); Cine(p, Vector3.Lerp(c + Vector3.up * .4f, c + q * Vector3.forward * 10f + Vector3.up * 3.4f, k), Mathf.Lerp(42f, 58f, k)); yield return null; }
            }
        }
        static Vector3 CatmullRom(Vector3[] p, int i, float t) { Vector3 a = p[Mathf.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Mathf.Min(p.Length - 1, i + 2)]; return .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (3 * b - a - 3 * c + d) * (t * t * t)); }

        IEnumerator Countdown()
        {
            _title = false; Ui.Show(UiScreen.None); yield return WaitSquirrels(); if (SkyDirector.Instance.Hour == 16.4f) SkyDirector.Instance.Begin(M.Seed); var me = Squirrel.Local; if (me && Cam.Target != me) Cam.Follow(me, true); Ui.FadeTo(0f, .3f); H.Visible = true; Poses(PoseMode.Stand); AudioDirector.Music(Bgm.Match, .25f); int last = 9; float w = Cam.CineWeight; if (w > 0f && Cam.CinePos == Vector3.zero) w = 0f;
            while (M && M.Current == Phase.Countdown) { float left = MatchManager.CountdownLength - M.PhaseTime; int n = Mathf.CeilToInt(left - .3f); Cam.CineWeight = Mathf.Lerp(w, 0f, Mathf.Clamp01(M.PhaseTime / 1.4f)); if (n != last && n >= 1 && n <= 3) { last = n; H.ShowBig(n.ToString(), Palette.Cream, .95f); AudioDirector.Play2D(Sfx.Count, .9f); Rumble.Pulse(.25f, .1f, .08f); } yield return null; }
        }
        IEnumerator Playing()
        {
            Cam.CineWeight = 0f; H.Visible = true; Poses(PoseMode.Play); Ui.FadeTo(0f, .2f); H.ShowBig("とべ！", Palette.Accent, 1.1f); AudioDirector.Play2D(Sfx.Go, 1f); Rumble.Pulse(.7f, .7f, .25f); Cam.Kick(8f); AudioDirector.Music(Bgm.Match, .3f); yield break;
        }
        IEnumerator Finish()
        {
            if (_paused) Resume(); H.ShowBig("しゅうりょう！", Palette.Accent, 3f); AudioDirector.Play2D(Sfx.Finish, 1f); AudioDirector.Music(Bgm.None, 1.2f); Rumble.Pulse(.9f, .6f, .5f); var me = Squirrel.Local; if (!me) yield break; Vector3 c0 = Cam.transform.position; float yaw = Cam.transform.eulerAngles.y + 180f; Cam.CinePos = c0; Cam.CineRot = Cam.transform.rotation; Cam.CineFov = Cam.Cam.fieldOfView; Cam.CineWeight = 0f;
            while (me && M && M.Current == Phase.Finish) { float t = M.PhaseTime; Cam.CineWeight = Mathf.Clamp01(t / .9f); Vector3 c = me.transform.position; Cine(c + Quaternion.Euler(0, yaw + 180f + t * 24f, 0) * new Vector3(0, 1.8f, 7.5f - t * .6f), c + Vector3.up * .4f, 46f); H.Visible = t < .3f; if (t > MatchManager.FinishLength - .55f) Ui.FadeTo(1f, .45f); yield return null; }
        }

        // ------------------------------------------------------------ 結果発表
        /// <summary>結果発表で使う控え。途中で誰かが抜けても、発表は最後まで続けられる</summary>
        sealed class Res
        {
            public Squirrel S; public int Slot, Banked, Carry; public string Name; public Color Color; public Vector3 At; public bool Me;
            public Res(Squirrel s) { S = s; Slot = s.Slot; Banked = s.Banked; Carry = s.Carry; Name = s.DisplayName; Color = s.TeamColor; At = s.transform.position; Me = s == Squirrel.Local; }
            public Vector3 Pos { get { if (S) At = S.transform.position; return At; } }
        }
        IEnumerator Result()
        {
            H.Visible = false; Ui.Show(UiScreen.None); Ui.FadeTo(1f, .1f); yield return new WaitForSecondsRealtime(.55f); var order = MatchManager.Ranking().ConvertAll(x => new Res(x)); if (order.Count == 0) yield break; Vector3 c = Map.StageCenter; Quaternion q = Quaternion.Euler(0, Map.StageYaw, 0); Poses(PoseMode.Stand); SkyDirector.Instance.Set(16.4f, Weather.Clear); AudioDirector.Music(Bgm.Result, .6f);
            var bySlot = new List<Res>(order); bySlot.Sort((a, b) => a.Slot.CompareTo(b.Slot)); int n = bySlot.Count; var shown = new int[4]; for (int i = 0; i < 4; i++) H.PlaceTag(i, Vector3.zero, Cam.Cam, false); for (int i = 0; i < n; i++) { H.ResultNames[i].text = bySlot[i].Name; H.ResultCounts[i].text = "0"; H.ResultBodies[i].color = bySlot[i].Color; }
            Vector3 Spot(int i) => bySlot[i].Pos; Vector3 mid = c + Vector3.up * 3.6f; bool tags = false; Cam.CineWeight = 1f; Ui.FadeTo(0f, .6f); int most = Mathf.Max(1, order.Count > 0 ? order[0].Banked : 1); float dur = Mathf.Clamp(1.6f + most * .06f, 2f, 4.6f); float t0 = Time.unscaledTime; H.ShowBig("けっかはっぴょう", Palette.Cream, 1.7f);
            IEnumerator Dolly(float from, float to, float secs, System.Action<float> tick) { for (float t = 0; t < secs; t += Time.unscaledDeltaTime) { float k = Smooth(t / secs); Cine(c + q * new Vector3(Mathf.Lerp(from, to, k), Mathf.Lerp(6.2f, 4.2f, k), Mathf.Lerp(20f, 15f, k)), mid, 46f); tick(k); if (tags) for (int i = 0; i < n; i++) H.PlaceTag(i, Spot(i) + Vector3.up * 1.7f, Cam.Cam, true); yield return null; } }
            yield return Dolly(-8f, -3f, 2.1f, _ => { }); tags = true;
            // どんぐりを積み上げながら数える
            yield return Dolly(-3f, 2.2f, dur, k => { int want = Mathf.FloorToInt(Mathf.Clamp01(k * 1.03f) * most + .001f); for (int i = 0; i < n; i++) while (shown[i] < Mathf.Min(want, bySlot[i].Banked)) { Pile(bySlot[i].Slot, shown[i], q); shown[i]++; H.ResultCounts[i].text = shown[i].ToString(); AudioDirector.Play2D(Sfx.ResultTick, .30f, .8f + .7f * shown[i] / most); } });
            for (int i = 0; i < n; i++) H.ResultCounts[i].text = bySlot[i].Banked.ToString(); yield return new WaitForSecondsRealtime(.55f);
            // 優勝者へ寄る
            bool draw = order.Count > 1 && order[0].Banked == order[1].Banked && order[0].Carry == order[1].Carry; var win = order[0]; bool mine = win.Me; foreach (var s in bySlot) if (s.S) s.S.Visual.Mode = s == win || (draw && s.Banked == win.Banked) ? PoseMode.Cheer : PoseMode.Sad; for (int i = 0; i < n; i++) H.PlaceTag(i, Vector3.zero, Cam.Cam, false);
            AudioDirector.Duck(.6f, 2.2f); AudioDirector.Play2D(Sfx.Fanfare, 1f); FxHub.Play(Fx.Confetti, c + Vector3.up * 5.5f + q * Vector3.forward * 1f, Vector3.up, 1.6f); Cam.Shake(.25f); Rumble.Pulse(.6f, .8f, .4f); H.WinnerText.text = draw ? "<size=70%>ひきわけ！</size>\n森いちばんの滑空王たち" : mine ? "<size=70%>ゆうしょう！</size>\nあなたが 森の滑空王！" : $"<size=70%>ゆうしょう</size>\n{win.Name}"; H.WinnerGroup.gameObject.SetActive(true); StartCoroutine(Ease.Tween(.5f, k => { H.WinnerGroup.alpha = Mathf.Clamp01(k); H.WinnerGroup.transform.localScale = Vector3.one * Mathf.LerpUnclamped(.5f, 1f, k); }, Ease.OutBack));
            Vector3 w = win.Pos; for (float t = 0; t < 3.4f; t += Time.unscaledDeltaTime) { float k = Ease.OutCubic(t / 3.4f); Cine(w + q * new Vector3(Mathf.Lerp(-3.4f, -1.2f, k), Mathf.Lerp(2.4f, 1.0f, k), Mathf.Lerp(8f, 5.0f, k)), w - Vector3.up * .12f, Mathf.Lerp(46f, 40f, k)); if (Mathf.Repeat(t, 1.1f) < Time.unscaledDeltaTime) FxHub.Play(Fx.Confetti, w + Vector3.up * 5f + q * new Vector3(Random.Range(-3f, 3f), 0, 1f), Vector3.up, 1f); yield return null; }
            StartCoroutine(Ease.Tween(.25f, k => H.WinnerGroup.alpha = 1f - k, Ease.InOut));
            // 順位表とボタン
            for (int i = 0; i < 4; i++) { var r = H.BoardRows[i]; bool on = i < order.Count; r.Root.gameObject.SetActive(on); if (!on) continue; var s = order[i]; r.Rank.text = (i + 1).ToString(); r.Name.text = s.Name + (s.Me && s.Name != "あなた" ? "<size=70%>（あなた）</size>" : ""); r.Count.text = s.Banked.ToString(); r.Carry.text = ""; r.Body.color = s.Color; }
            Ui.Again.gameObject.SetActive(M.IsServer); H.BoardStats.text = M.IsServer ? "" : "ホストが次の試合を始めるのを待っています"; Ui.Show(UiScreen.Result); StartCoroutine(Ease.Tween(.5f, k => H.BoardRoot.anchoredPosition = new Vector2(Mathf.LerpUnclamped(900f, 0f, k), H.BoardRoot.anchoredPosition.y), Ease.OutBack)); if (!M.IsServer) Ui.ToTitle.Select();
            for (float t = 0; ; t += Time.unscaledDeltaTime) { float a = Mathf.Sin(t * .22f) * 5f; float into = Smooth(t / 1.6f); Vector3 focus = Vector3.Lerp(w - Vector3.up * .12f, c + Vector3.up * 3.5f + q * Vector3.left * 4.6f, into); Vector3 p = Vector3.Lerp(w + q * new Vector3(-1.2f, 1.0f, 5.0f), c + q * Quaternion.Euler(0, a, 0) * new Vector3(-2.5f, 3.8f, 16f), into); Cine(p, focus, Mathf.Lerp(40f, 46f, into)); if (Mathf.Repeat(t, 3.2f) < Time.unscaledDeltaTime) FxHub.Play(Fx.Confetti, w + Vector3.up * 6f, Vector3.up, .8f); yield return null; }
        }
        /// <summary>足もとの横に、下から順に山を作る</summary>
        void Pile(int slot, int i, Quaternion q)
        {
            if (_pile.Count > 260 || !AcornField.Instance) return; int layer = 0, left = i, cap = 18; while (left >= cap && layer < 7) { left -= cap; layer++; cap = Mathf.Max(3, cap - 3); } float r = Mathf.Lerp(1.12f, .1f, layer / 6f) * Mathf.Sqrt((left + .5f) / cap); float a = left * 2.4f + layer; Vector3 b = Map.StageCenter + q * new Vector3((slot - 1.5f) * 3.1f, .55f, 1.75f) + new Vector3(Mathf.Cos(a) * r, .22f + layer * .32f, Mathf.Sin(a) * r);
            var g = Instantiate(AcornField.Instance.AcornPrefab, b, Quaternion.Euler(Random.Range(-60, 60), Random.Range(0, 360), Random.Range(-60, 60))); foreach (var x in g.GetComponentsInChildren<MeshRenderer>()) if (x.name == "Glint") x.enabled = false; g.transform.localScale = Vector3.one * .85f; _pile.Add(g.transform); StartCoroutine(Fall(g.transform, b));
        }
        static IEnumerator Fall(Transform t, Vector3 to) { for (float k = 0; k < 1f && t; k += Time.unscaledDeltaTime * 3.2f) { t.position = to + Vector3.up * (Mathf.Abs(Mathf.Cos(k * Mathf.PI * 1.5f)) * (1f - k) * 3.4f); yield return null; } if (t) t.position = to; }
        void ClearResult() { foreach (var t in _pile) if (t) Destroy(t.gameObject); _pile.Clear(); for (int i = 0; i < 4; i++) H.ResultTags[i].gameObject.SetActive(false); H.WinnerGroup.gameObject.SetActive(false); }

        // ------------------------------------------------------------ 操作
        public void Again() { if (M && M.IsServer && !_busy) StartCoroutine(AgainRun()); }
        IEnumerator AgainRun() { _busy = true; Ui.FadeTo(1f, .4f); yield return new WaitForSecondsRealtime(.45f); _busy = false; M.Restart(); }
        public void GoTitle() { if (!_busy) StartCoroutine(TitleRun()); }
        IEnumerator TitleRun()
        {
            _busy = true; Ui.FadeTo(1f, .4f); AudioDirector.Music(Bgm.None, .4f); yield return new WaitForSecondsRealtime(.45f); if (_run != null) StopCoroutine(_run); Time.timeScale = 1f; Session.Online?.Leave(); Session.Instance.Leave(); var net = Session.Instance.Net; float t = 0; while (net && net.ShutdownInProgress && (t += Time.unscaledDeltaTime) < 3f) yield return null; if (net) Destroy(net.gameObject);   /* DDOL に残る古い NetworkManager を片付ける */ yield return null; SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
        public void Resume() { _paused = false; Time.timeScale = 1f; Ui.Show(UiScreen.None); }

        void Update()
        {
            LobbyTick(); if (_title) { _orbit += Time.unscaledDeltaTime; Vector3 t = Map.GiantTree; float sway = Mathf.Sin(_orbit * .09f); Cam.CineWeight = 1f; Vector3 p = t + Quaternion.Euler(0, 176f + sway * 15f, 0) * new Vector3(0, 0, 168f); p.y = 9.5f + Mathf.Sin(_orbit * .13f) * 3f; Cine(p, t + Vector3.up * 50f, 54f); Cam.SetFocus(120f);   /* 池ごしに巨木を見上げる */ }
            if (!M || !M.IsSpawned) return; bool start = (Gamepad.current?.startButton.wasPressedThisFrame ?? false) || (Keyboard.current?.escapeKey.wasPressedThisFrame ?? false);
            if (M.Current == Phase.Intro && M.PhaseTime > 1f && (start || (Gamepad.current?.buttonSouth.wasPressedThisFrame ?? false) || (Keyboard.current?.enterKey.wasPressedThisFrame ?? false)) && M.IsServer) M.SkipIntroRpc();
            else if (start && M.Current == Phase.Playing) { if (!_paused && Ui.Now == UiScreen.None) { _paused = true; if (!_online) Time.timeScale = 0f; AudioDirector.Play2D(Sfx.UiOk, .7f); Ui.Show(UiScreen.Pause); } else if (_paused && Ui.Now == UiScreen.Pause) Resume(); }
        }
    }
}

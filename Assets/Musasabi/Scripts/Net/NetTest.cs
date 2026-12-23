#if UNITY_EDITOR || DEBUG
using System.Collections; using System.IO; using System.Text; using UnityEngine;

namespace Musasabi
{
    /// <summary>
    /// 通信対戦と通しプレイの自動検証(開発ビルドのみ)。起動引数:
    /// -mtest host|join|solo  -mplayers 人数  -mlen 試合秒数  -mout 記録先  -mquit 結果画面から終了までの秒数  -mleave 開始後に抜ける秒数  -mwait 参加までの待ち秒数
    /// </summary>
    public sealed class NetTest : MonoBehaviour
    {
        static string Arg(string k, string d) { var a = System.Environment.GetCommandLineArgs(); for (int i = 0; i + 1 < a.Length; i++) if (a[i] == k) return a[i + 1]; return d; }
        static float Num(string k, float d) => float.TryParse(Arg(k, ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : d;
        StreamWriter _w; float _fps, _worst; int _frames, _slow; float _acc;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { string m = Arg("-mtest", ""); if (m.Length == 0) return; var o = new GameObject("NetTest"); DontDestroyOnLoad(o); o.AddComponent<NetTest>().StartCoroutine(o.GetComponent<NetTest>().Run(m)); }
        void Log(string s) { _w.WriteLine($"{Time.realtimeSinceStartup:0.00} {s}"); _w.Flush(); }
        void Update() { float d = Time.unscaledDeltaTime; _acc += d; _frames++; if (d > _worst) _worst = d; if (d > 1 / 30f) _slow++; }

        IEnumerator Run(string mode)
        {
            _w = new StreamWriter(Arg("-mout", "nettest.log"), false, new UTF8Encoding(false)); Application.logMessageReceived += (c, st, t) => { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) Log("ERR " + c.Split('\n')[0]); };
            MatchManager.MatchLength = Num("-mlen", 40f); MatchManager.SkipIntro = Arg("-mintro", "0") != "1"; while (!GameUi.Instance || GameUi.Instance.Now != UiScreen.Title) yield return null; yield return new WaitForSecondsRealtime(1f + Num("-mwait", 0f));
            Log("start " + mode); string keep = PlayerPrefs.GetString("name", ""); var d = MatchDirector.Instance; if (mode == "solo") d.StartSolo(); else if (mode == "host") d.HostDirect("ホスト"); else d.JoinDirect("さんか" + Arg("-mid", "1"), "127.0.0.1");
            if (keep.Length > 0) PlayerPrefs.SetString("name", keep); else PlayerPrefs.DeleteKey("name");   // 検証用の名前を本人の設定に残さない
            float n = 0, end = 0, begun = 0, quit = Num("-mquit", 10f), leave = Num("-mleave", 0f); int need = (int)Num("-mplayers", 2); bool left = false; Phase last = Phase.Lobby; int rounds = (int)Num("-mrounds", 1), round = 1;
            while (true)
            {
                yield return null; var m = MatchManager.Instance; d = MatchDirector.Instance; if (mode == "host" && m && m.IsSpawned && m.Current == Phase.Lobby && Session.Instance.PlayerCount >= need) { yield return new WaitForSecondsRealtime(1.5f); Log("begin players=" + Session.Instance.PlayerCount); d.LobbyBegin(); }
                if (m && m.IsSpawned && m.Current != last) { last = m.Current; Log("phase " + last); if (last == Phase.Playing) { begun = Time.realtimeSinceStartup; _acc = 0; _frames = 0; _slow = 0; _worst = 0; } if (last == Phase.Result) end = Time.realtimeSinceStartup; if (last != Phase.Result) end = 0; }
                if (Squirrel.Local && !AutoPilot.On && last >= Phase.Playing) Log("auto " + AutoPilot.Enable()); if (AutoPilot.On && (!Squirrel.Local || AutoPilot.Brain == null || !Squirrel.Local.IsSpawned)) AutoPilot.Off();
                if ((n += Time.unscaledDeltaTime) >= 1f)
                {
                    n = 0; var b = new StringBuilder(); if (m && m.IsSpawned) { b.Append($"P{(int)m.Current} t{m.PhaseTime:0.00} seed{m.Seed}"); var l = new System.Collections.Generic.List<Squirrel>(Squirrel.All); l.Sort((x, y) => x.Slot - y.Slot); foreach (var s in l) { var p = s.transform.position; b.Append($" | {s.Slot}{(s.IsOwner ? "*" : "")} {s.DisplayName} {s.State} ({p.x:0.0},{p.y:0.0},{p.z:0.0}) c{s.Carry} b{s.Banked} h{s.StatHits} s{s.StatStunned}"); if (Arg("-mbrain", "0") == "1") { var br = s.Brain ?? (s == Squirrel.Local ? AutoPilot.Brain : null); if (br != null) b.Append(" [" + br.Debug + "]"); } } b.Append($" | sky {(SkyDirector.Instance ? SkyDirector.Instance.Now + " " + SkyDirector.Instance.Hour.ToString("0.0") : "")}"); }
                    else b.Append("no match, ui=" + (GameUi.Instance ? GameUi.Instance.Now + " msg=" + GameUi.Instance.TitleSub.text.Replace("\n", " ") : "-")); b.Append($" | fps {_frames / Mathf.Max(.01f, _acc):0} slow{_slow} worst{_worst * 1000:0}ms mem{System.GC.GetTotalMemory(false) >> 20}"); Log(b.ToString());
                }
                if (!left && (leave > 0 && begun > 0 && Time.realtimeSinceStartup - begun > leave || Num("-mresultleave", 0f) > 0 && end > 0 && Time.realtimeSinceStartup - end > Num("-mresultleave", 0f))) { left = true; Log("leave"); d.GoTitle(); end = Time.realtimeSinceStartup; last = Phase.Lobby; }
                if (end > 0 && Time.realtimeSinceStartup - end > quit) { if (round < rounds && !left) { round++; end = 0; Log("round " + round); if (mode != "join") { if (Arg("-magain", "again") == "title") { d.GoTitle(); last = Phase.Lobby; yield return new WaitForSecondsRealtime(4f); Log("title ui=" + GameUi.Instance.Now); MatchDirector.Instance.StartSolo(); } else d.Again(); } } else { Log("quit"); _w.Close(); Application.Quit(); yield break; } }
            }
        }
    }
}
#endif

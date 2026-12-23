using System;
using System.IO;
using Epic.OnlineServices;
using Epic.OnlineServices.Connect;
using Epic.OnlineServices.Lobby;
using PlayEveryWare.EpicOnlineServices;
using PlayEveryWare.EpicOnlineServices.Samples.Network;
using UnityEngine;

namespace Musasabi
{
    /// <summary>
    /// Epic Online Services での対戦。端末ごとの匿名ログイン(Epic アカウント不要)→ 6文字の部屋コードでロビーを作る/探す → 部屋主へ P2P で接続する。
    /// ゲーム本体は IOnlineBackend だけを見ているので、ここを差し替えれば別のサービスにもできる。
    /// </summary>
    public sealed class EosBackend : MonoBehaviour, IOnlineBackend
    {
        const string Bucket = "musasabi:v1", CodeKey = "CODE", Letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; const uint MaxMembers = 4;
        EOSTransport _transport; string _lobby = "", _status = ""; bool _owner, _busy; int _ticket;
        public string Status => _status;
        public bool Ready => _configured && !_busy;
        bool _configured;
        ProductUserId Me => EOSManager.Instance.GetProductUserId();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var o = new GameObject("EosBackend"); DontDestroyOnLoad(o); var b = o.AddComponent<EosBackend>(); b._configured = Configured(); b._status = b._configured ? "部屋コードで集まれます" : "EOS の設定がまだありません（NETWORKING.md を参照）"; Session.Online = b;
        }

        /// <summary>開発者ポータルの ID が入っているか。空のまま EOSManager を起動するとエラーになるため、先に確かめる</summary>
        static bool Configured()
        {
            try
            {
                string dir = Path.Combine(Application.streamingAssetsPath, "EOS"), p = Path.Combine(dir, "eos_product_config.json"), w = Path.Combine(dir, "eos_windows_config.json");
                if (!File.Exists(p) || !File.Exists(w)) return false; var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(p), "\"ProductId\"\\s*:\\s*\"([^\"]*)\"");
                return m.Success && Guid.TryParse(m.Groups[1].Value, out var id) && id != Guid.Empty;
            }
            catch (Exception e) { Debug.LogWarning("[EOS] 設定を読めませんでした: " + e.Message); return false; }
        }

        // ------------------------------------------------------------ IOnlineBackend
        public void Host(Action<bool, string> done) => Run(done, ok => Login(ok, () => Create(ok)));
        public void Join(string code, Action<bool, string> done)
        {
            code = (code ?? "").Trim().ToUpperInvariant(); if (code.Length != 6) { done(false, "部屋コードは6文字です"); return; }
            Run(done, ok => Login(ok, () => Search(code, ok)));
        }

        public void Leave()
        {
            _ticket++; _busy = false; RoomCode = ""; if (_lobby.Length == 0) return; string id = _lobby; _lobby = ""; var l = EOSManager.Instance.GetEOSLobbyInterface(); if (l == null) return;
            if (_owner) { var o = new DestroyLobbyOptions { LocalUserId = Me, LobbyId = id }; l.DestroyLobby(ref o, null, (ref DestroyLobbyCallbackInfo i) => Warn("部屋を閉じる", i.ResultCode)); }
            else { var o = new LeaveLobbyOptions { LocalUserId = Me, LobbyId = id }; l.LeaveLobby(ref o, null, (ref LeaveLobbyCallbackInfo i) => Warn("退室", i.ResultCode)); }
        }
        void OnApplicationQuit() => Leave();

        /// <summary>途中でやめた通信の返事が後から届いても、画面を動かさないようにする</summary>
        void Run(Action<bool, string> done, Action<Action<bool, string>> work)
        {
            if (!_configured) { done(false, _status); return; } if (_busy) { done(false, "通信中です"); return; }
            _busy = true; int t = ++_ticket; void Finish(bool ok, string m) { if (t != _ticket) return; _busy = false; _status = m; if (!ok) Debug.LogWarning("[EOS] " + m); done(ok, m); }
            try { work(Finish); } catch (Exception e) { Finish(false, "EOS を始められませんでした: " + e.Message); }
        }
        static void Warn(string what, Result r) { if (r != Result.Success && r != Result.NotFound) Debug.LogWarning($"[EOS] {what}: {r}"); }
        static string Text(string what, Result r) => r switch { Result.NoConnection => "インターネットにつながっていません", Result.TimedOut => "時間切れです。もう一度ためしてください", Result.InvalidAuth or Result.InvalidCredentials => "EOS の ID が正しくないようです", _ => $"{what}（{r}）" };

        // ------------------------------------------------------------ ログイン
        void Login(Action<bool, string> fail, Action next)
        {
            if (!FindAnyObjectByType<EOSManager>()) new GameObject("EOSManager").AddComponent<EOSManager>();
            var cn = EOSManager.Instance.GetEOSConnectInterface(); if (cn == null) { fail(false, "EOS を起動できませんでした"); return; }
            if (Me != null && Me.IsValid()) { next(); return; }
            var o = new CreateDeviceIdOptions { DeviceModel = "PC" };   // 端末名などの個人情報は送らない
            cn.CreateDeviceId(ref o, null, (ref CreateDeviceIdCallbackInfo i) =>
            {
                if (i.ResultCode != Result.Success && i.ResultCode != Result.DuplicateNotAllowed) { fail(false, Text("端末の登録に失敗しました", i.ResultCode)); return; }
                EOSManager.Instance.StartConnectLoginWithDeviceToken("Musasabi", r =>
                {
                    if (r.ResultCode == Result.Success) next();
                    else if (r.ResultCode == Result.InvalidUser) EOSManager.Instance.CreateConnectUserWithContinuanceToken(r.ContinuanceToken, c => { if (c.ResultCode == Result.Success) next(); else fail(false, Text("利用者の作成に失敗しました", c.ResultCode)); });
                    else fail(false, Text("ログインに失敗しました", r.ResultCode));
                });
            });
        }

        // ------------------------------------------------------------ 部屋
        static string NewCode() { var b = new byte[6]; using (var g = System.Security.Cryptography.RandomNumberGenerator.Create()) g.GetBytes(b); var c = new char[6]; for (int i = 0; i < 6; i++) c[i] = Letters[b[i] % Letters.Length]; return new string(c); }
        EOSTransport Transport() { if (!_transport) { _transport = Session.Instance.Net.gameObject.GetComponent<EOSTransport>(); if (!_transport) _transport = Session.Instance.Net.gameObject.AddComponent<EOSTransport>(); } return _transport; }

        void Create(Action<bool, string> done)
        {
            var l = EOSManager.Instance.GetEOSLobbyInterface(); string code = NewCode();
            var o = new CreateLobbyOptions { LocalUserId = Me, MaxLobbyMembers = MaxMembers, PermissionLevel = LobbyPermissionLevel.Publicadvertised, PresenceEnabled = false, AllowInvites = false, BucketId = Bucket, DisableHostMigration = true, EnableRTCRoom = false, EnableJoinById = false, RejoinAfterKickRequiresInvite = false };
            l.CreateLobby(ref o, null, (ref CreateLobbyCallbackInfo i) =>
            {
                if (i.ResultCode != Result.Success) { done(false, Text("部屋を作れませんでした", i.ResultCode)); return; } _lobby = i.LobbyId; _owner = true;
                var mo = new UpdateLobbyModificationOptions { LocalUserId = Me, LobbyId = _lobby }; var r = l.UpdateLobbyModification(ref mo, out var mod); if (r != Result.Success) { Leave(done, Text("部屋コードを付けられませんでした", r)); return; }
                var a = new LobbyModificationAddAttributeOptions { Attribute = new AttributeData { Key = CodeKey, Value = new AttributeDataValue { AsUtf8 = code } }, Visibility = LobbyAttributeVisibility.Public }; r = mod.AddAttribute(ref a);
                if (r != Result.Success) { mod.Release(); Leave(done, Text("部屋コードを付けられませんでした", r)); return; }
                var u = new UpdateLobbyOptions { LobbyModificationHandle = mod };
                l.UpdateLobby(ref u, null, (ref UpdateLobbyCallbackInfo j) =>
                {
                    mod.Release(); if (j.ResultCode != Result.Success) { Leave(done, Text("部屋コードを付けられませんでした", j.ResultCode)); return; }
                    if (Session.Instance.HostWith(Transport())) { RoomCode = code; done(true, "部屋コード  " + code); } else Leave(done, "部屋を開けませんでした");
                });
            });
        }
        public string RoomCode { get; private set; } = "";   // ロビー画面に出す
        void Leave(Action<bool, string> done, string msg) { int t = _ticket; Leave(); _ticket = t; done(false, msg); }

        void Search(string code, Action<bool, string> done)
        {
            var l = EOSManager.Instance.GetEOSLobbyInterface(); var so = new CreateLobbySearchOptions { MaxResults = 2 }; var r = l.CreateLobbySearch(ref so, out var search); if (r != Result.Success) { done(false, Text("部屋をさがせませんでした", r)); return; }
            void Param(string k, string v) { var p = new LobbySearchSetParameterOptions { ComparisonOp = ComparisonOp.Equal, Parameter = new AttributeData { Key = k, Value = new AttributeDataValue { AsUtf8 = v } } }; Warn("検索条件", search.SetParameter(ref p)); }
            Param("bucket", Bucket); Param(CodeKey, code); var fo = new LobbySearchFindOptions { LocalUserId = Me };
            search.Find(ref fo, null, (ref LobbySearchFindCallbackInfo i) =>
            {
                var co = new LobbySearchGetSearchResultCountOptions(); if (i.ResultCode != Result.Success || search.GetSearchResultCount(ref co) == 0) { search.Release(); done(false, i.ResultCode == Result.Success || i.ResultCode == Result.NotFound ? "その部屋は見つかりませんでした" : Text("部屋をさがせませんでした", i.ResultCode)); return; }
                var ro = new LobbySearchCopySearchResultByIndexOptions { LobbyIndex = 0 }; var q = search.CopySearchResultByIndex(ref ro, out var d); search.Release(); if (q != Result.Success) { done(false, Text("部屋の情報を読めませんでした", q)); return; }
                var io = new LobbyDetailsCopyInfoOptions(); q = d.CopyInfo(ref io, out var info); if (q != Result.Success || info == null) { d.Release(); done(false, Text("部屋の情報を読めませんでした", q)); return; }
                var owner = info.Value.LobbyOwnerUserId; var jo = new JoinLobbyOptions { LobbyDetailsHandle = d, LocalUserId = Me, PresenceEnabled = false };
                l.JoinLobby(ref jo, null, (ref JoinLobbyCallbackInfo j) =>
                {
                    d.Release(); if (j.ResultCode != Result.Success) { done(false, j.ResultCode == Result.LobbyTooManyPlayers ? "満員です" : Text("部屋に入れませんでした", j.ResultCode)); return; }
                    _lobby = j.LobbyId; _owner = false; RoomCode = code; var t = Transport(); t.ServerUserIdToConnectTo = owner; if (Session.Instance.JoinWith(t)) done(true, "部屋コード  " + code); else Leave(done, "部屋主につながりませんでした");
                });
            });
        }
    }
}

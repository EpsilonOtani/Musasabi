using System;
using System.Collections.Generic;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.SinglePlayer;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Musasabi
{
    /// <summary>
    /// 接続方法の切り替え。ゲーム側は「ホストか参加者か」だけを知っていればよく、通信路(ひとり用 / 直接接続 / EOS)はここで差し替える。
    /// </summary>
    public sealed class Session : MonoBehaviour
    {
        public static Session Instance { get; private set; }
        public NetworkManager Net; public SinglePlayerTransport Single; public UnityTransport Direct;
        /// <summary>EOS を使うときの橋渡し。EOS プラグインの設定が済んでいるときだけ登録される。</summary>
        public static IOnlineBackend Online;
        public string LocalName = "あなた";
        readonly Dictionary<ulong, string> _names = new Dictionary<ulong, string>();
        public string PlayerName(ulong id) => id == NetworkManager.ServerClientId ? LocalName : _names.TryGetValue(id, out var n) ? n : "";
        public bool IsOffline { get; private set; }
        public int PlayerCount => Net && Net.IsServer ? Net.ConnectedClientsIds.Count : 0;
        public event Action<string> Disconnected;

        void Awake() { Instance = this; Net.ConnectionApprovalCallback = Approve; Net.OnClientDisconnectCallback += OnLeft; }
        void OnDestroy() { if (Net) Net.OnClientDisconnectCallback -= OnLeft; if (Instance == this) Instance = null; }

        void Prepare(NetworkTransport t) { Net.NetworkConfig.NetworkTransport = t; Net.NetworkConfig.ConnectionApproval = true; Net.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(Clean(LocalName)); _names.Clear(); }
        static string Clean(string s) { s = (s ?? "").Trim(); return s.Length > 8 ? s.Substring(0, 8) : s; }

        public bool StartOffline() { IsOffline = true; Prepare(Single); return Net.StartHost(); }
        public bool HostDirect(ushort port) { IsOffline = false; Prepare(Direct); Direct.SetConnectionData("127.0.0.1", port, "0.0.0.0"); return Net.StartHost(); }
        public bool JoinDirect(string ip, ushort port) { IsOffline = false; Prepare(Direct); Direct.SetConnectionData(ip, port); return Net.StartClient(); }
        public bool HostWith(NetworkTransport t) { IsOffline = false; Prepare(t); return Net.StartHost(); }
        public bool JoinWith(NetworkTransport t) { IsOffline = false; Prepare(t); return Net.StartClient(); }
        public void Leave() { if (Net.IsListening) Net.Shutdown(); }

        /// <summary>満員・試合中の途中参加は断る</summary>
        void Approve(NetworkManager.ConnectionApprovalRequest q, NetworkManager.ConnectionApprovalResponse r)
        {
            r.CreatePlayerObject = false; bool host = q.ClientNetworkId == NetworkManager.ServerClientId; bool lobby = !MatchManager.Instance || MatchManager.Instance.Current == Phase.Lobby;
            if (!host && Net.ConnectedClientsIds.Count >= 4) { r.Approved = false; r.Reason = "満員です"; return; }
            if (!host && !lobby) { r.Approved = false; r.Reason = "試合中です。終わるまで待ってください"; return; }
            if (!host) { var b = q.Payload; _names[q.ClientNetworkId] = b != null && b.Length <= 64 ? Clean(Encoding.UTF8.GetString(b)) : ""; } r.Approved = true;
        }
        void OnLeft(ulong id) { if (Net.IsServer) { _names.Remove(id); return; } Disconnected?.Invoke(string.IsNullOrEmpty(Net.DisconnectReason) ? "接続が切れました" : Net.DisconnectReason); }
    }

    /// <summary>EOS などオンラインサービスの実装が満たす口</summary>
    public interface IOnlineBackend { string Status { get; } bool Ready { get; } /* いま入っている部屋のコード(なければ空) */ string RoomCode { get; } void Host(Action<bool, string> done); void Join(string code, Action<bool, string> done); void Leave(); }
}

# 通信対戦のしくみと設定

## 構成

| 項目 | 内容 |
|---|---|
| ゲームの同期 | Netcode for GameObjects 2.14.0（ホスト兼サーバー方式、最大4人） |
| 通信路 | ひとり用 = `SinglePlayerTransport` / 同じネットワーク = `UnityTransport`（UDP 7777） / インターネット = EOS P2P（`EOSTransport`） |
| オンラインサービス | Epic Online Services プラグイン 6.3.2（`Packages/com.playeveryware.eos-6.3.2.tgz`、MIT） |
| 部屋 | EOS ロビー + 6文字の部屋コード。ログインは端末ごとの匿名 ID（Epic アカウント不要） |

「ひとりで遊ぶ」も中身はホスト1人 + NPC 3体の通信対戦です。オンライン用に作り直す部分はなく、通信路だけが替わります。

### だれが何を決めるか

| 対象 | 決める側 | 理由 |
|---|---|---|
| 自分のムササビの移動・腕の形 | 各プレイヤー | スティックへの反応を遅らせないため |
| NPC の移動 | ホスト | 頭脳がホストで動くため |
| どんぐりを拾う・納める・投げる・当たり・スタン | ホスト | 二重取りや食い違いを防ぐため |
| 試合の段階・残り時間・天候の種・順位 | ホスト | 全員で同じ結果にするため |

移動は各プレイヤーの申告を信じる方式なので、改造クライアントへの対策にはなりません。ランキング戦などを作る場合は、移動の検査をホスト側に足してください。

### 参加と退出

- 参加できるのはロビー中だけです。試合中の参加と5人目は理由を表示して断ります。
- 参加者が抜けると、そのムササビは消えて試合は続きます。
- ホストが抜けると全員がタイトルに戻ります（ホストの引き継ぎはありません）。

### おもなファイル

| ファイル | 役割 |
|---|---|
| `Scripts/Net/Session.cs` | 通信路の切り替え、参加の承認、`IOnlineBackend`（オンラインサービスの差し込み口） |
| `Scripts/Net/Eos/EosBackend.cs` | EOS のログイン、部屋の作成と検索、P2P 接続 |
| `Scripts/Net/Eos/EOSTransport*.cs` | EOS プラグイン付属サンプルの通信路（MIT、Epic Games） |
| `Scripts/Net/NetTest.cs` | 複数プロセスの自動検証（開発ビルドのみ） |

## EOS を使えるようにする手順

最初は無効（`EOS_DISABLE`）にしてあります。プラグインは ID が未設定だとビルドを止めるためです。

1. [Epic Games Developer Portal](https://dev.epicgames.com/portal/) で組織と製品を作る。
2. 製品の設定で「クライアント」を作り、ポリシーは **Peer2Peer** を選ぶ（ロビーと P2P が使えるもの）。
3. Unity のメニュー **Musasabi > EOS > 有効にする** を押し、再コンパイルを待つ。
4. **EOS Plugin > EOS Configuration** を開き、ポータルの次の値を自分で入力して保存する。
   - Product ID / Sandbox ID / Deployment ID / Client ID / Client Secret
   - Encryption Key は画面のボタンで生成する
   - Windows のタブでも、使う Deployment と Client を選ぶ
5. 再生して **みんなで遊ぶ** を開き、「部屋を作る」を押すと6文字の部屋コードが出る。相手は同じコードを入れて参加する。

設定は `Assets/StreamingAssets/EOS/*.json` に保存されます。秘密の値を含むため `.gitignore` に入れてあります。公開リポジトリには入れないでください。

## 自動検証のしかた

開発ビルド（**Musasabi > 9. Windows ビルド (開発・検証用)**）を2つ起動します。

```powershell
Start-Process .\Builds\Dev\Musasabi.exe "-mtest host -mplayers 2 -mlen 60 -mout host.log"
Start-Process .\Builds\Dev\Musasabi.exe "-mtest join -mlen 60 -mout join.log"
```

それぞれのログに、毎秒の試合段階・全員の位置・どんぐりの数・フレームレートが残ります。

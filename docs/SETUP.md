# 環境構築

## 動作確認した環境

| 項目 | 内容 |
|---|---|
| OS | Windows |
| GPU | NVIDIA GeForce RTX 4060 Ti（VRAM 8GB） |
| Unity | 6.6（6000.6.11f1）、テンプレート Universal 3D |
| LLM | Ollama ＋ `gemma4:e4b`（100% GPUで動作） |

`gemma4:e4b` が8GBのGPUに収まらない場合は、`gemma4:e2b` に切り替えてください（`OllamaClient` の `Model` 欄）。

## 1. Ollamaとモデル

1. [ollama.com](https://ollama.com) からOllamaをインストールする
2. PowerShellでモデルを取得して、動くか確認する

```powershell
ollama pull gemma4:e4b
ollama run gemma4:e4b
```

3. 別のPowerShellで `ollama ps` を実行し、PROCESSOR が `100% GPU` になっているか確認する

Unityからと同じ形（HTTP）で呼べるかは、次のコマンドで確認できます。

```powershell
$body = @{
  model = "gemma4:e4b"; stream = $false
  messages = @(@{ role = "user"; content = "損益分岐点を一言で説明して" })
} | ConvertTo-Json -Depth 5
$res = Invoke-RestMethod -Uri "http://localhost:11434/api/chat" -Method Post `
  -Body ([System.Text.Encoding]::UTF8.GetBytes($body)) -ContentType "application/json; charset=utf-8"
$res.message.content
```

## 2. Unityプロジェクト

1. Unity Hubで新規プロジェクトを作る（テンプレート **Universal 3D**）
2. **Edit → Project Settings → Player** で次の2つを設定する
   - Other Settings →「Allow downloads over HTTP」→ **Always allowed**（Unityは初期設定でhttp通信をブロックするため）
   - Resolution and Presentation →「Run In Background」にチェック（録画中やバックグラウンドでも止まらないようにするため）
3. このリポジトリの `Assets/Scripts` の7ファイルを、プロジェクトの `Assets/Scripts` にコピーする
4. **File → Build Profiles** の Scene List に、使うシーンが入っていることを確認する（バッチ実行で、1回ごとにシーンを読み込み直すため）

## 3. シーンの準備

1. Hierarchyで空のGameObjectを作り、名前を `CafeSimulation` にする
2. 次のコンポーネントを付ける
   - `CafeSimulation`（必須）
   - `CafeVisuals`（3D素材を差し替える場合）
   - `ExperimentBatch`（複数の条件を自動で回す場合）
   - `OllamaClient` と `CafeHUD`、`StaffAgents` は、なければPlay時に自動で追加されます
3. ▶ Play

素材を入れなくても、箱とカプセルで組み立てた店で動きます。

## 4. 3D素材を使う場合（任意）

1. [Kenney Furniture Kit](https://kenney.nl/assets/furniture-kit) と [Kenney Mini Characters 1](https://kenney.nl/assets/mini-characters-1) をダウンロードする
2. 同じ名前の `Models` フォルダがぶつからないように、`Assets/Furniture` と `Assets/Characters` に分けて取り込む
3. キャラクターのFBXの Rig → Animation Type を **Generic** にする
4. `CafeVisuals` の枠に素材を入れる

| 枠 | 使ったファイル |
|---|---|
| Table Prefab | `table` |
| Chair Prefab | `chairCushion` |
| Coffee Machine Prefab | `kitchenCoffeeMachine` |
| Plant Prefab | `pottedPlant` |
| Decor Prefabs | `bookcaseClosed`、`lampRoundFloor` |
| Customer / Manager / Deputy Prefab | `character-…` から好きなもの |
| Walk / Idle / Sit Clip | キャラクターのFBX内の `walk` / `idle` / `sit` |

向きや大きさは `Chair Yaw Offset`、`Character Yaw Offset`、`Person Height`、`Counter Height` で調整できます。カメラの数値はPlay中に動かすとその場で反映されます。

## 操作

| キー | 動作 |
|---|---|
| H | 画面のパネルを表示／非表示 |
| R | 実験終了後の結果画面を表示／非表示 |

## 出力

プロジェクトフォルダ直下の `Logs/` に保存されます。

| ファイル | 内容 |
|---|---|
| `cafe_….csv` | 毎日の数字と会議の全文 |
| `cafe_….png` | 結果画面の画像 |
| `batch_日時.csv` | バッチ実行のまとめ（1回1行） |

## 注意

- Play中に素材の取り込みやスクリプトの入れ替えをしない（シミュレーションの状態が壊れます）
- zipを `Assets` の中で展開しない（スクリプトが重複してコンパイルエラーになります）
- 長時間のバッチ実行の前に、PCのスリープを切っておく

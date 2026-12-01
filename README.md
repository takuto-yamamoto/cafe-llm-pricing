# Café LLM — 3D仮想カフェで、LLMの店長は「正解の価格」にたどり着けるか

> **English summary:** A small Unity simulation in which a locally hosted LLM (Gemma 4 E4B via Ollama) runs a 3D café as a two-person management team. Customers walk past, look at the menu price, come in, and leave when every seat is taken. Because the demand model is known, the profit-maximizing price can be computed by Monte Carlo, so each LLM run can be scored against a ground truth. Swapping the personas of the manager (ENTJ / ISTJ) and the deputy changed the outcome sharply: 84% vs 44% of the attainable profit over 20 days.

![実験結果画面（店長ENTJ × 副店長ISTJ）](docs/images/result_run09_manager-ENTJ_seed5.png)

![3Dカフェの営業と朝のミーティング](docs/images/cafe_demo.gif)

## 概要

- Unityで小さな3Dカフェを作り、ローカルで動く言語モデル（Gemma 4 E4B）に**店長と副店長**を任せました
- 客は通りを歩き、メニューの価格を見て入店するかどうかを決めます。席が埋まっていれば入れずに帰ります
- 需要のモデルは分かっているので、**利益が最大になる価格（正解）をあらかじめ計算できます**。LLMの判断を「正解からどれだけ離れたか」で評価できるようにしたのが、この作品のポイントです
- 毎朝、副店長の報告 → 店長の案 → 副店長の意見 → 店長の決定 という会議をLLMどうしで行い、その日の価格を決めます

## 主な結果

店長と副店長の性格（プロンプトで与えるMBTI風のペルソナ）を入れ替えて、各5回、20日間ずつ営業させました。

![価格の推移](docs/images/price_trajectories.png)

| 指標（5回の平均） | 店長ENTJ × 副店長ISTJ | 店長ISTJ × 副店長ENTJ |
|---|---|---|
| 達成率（正解の価格で営業した場合の利益に対する割合） | **84%** | 44% |
| 最終価格（正解 750円） | **728円** | 480円 |
| 正解付近（最大利益の97%以内）に着いた回数 | **5回中4回** | 5回中0回 |
| 満席で帰った客（20日合計） | 280人 | 776人 |

![達成率](docs/images/achievement_by_seed.png)

- 決定権を持つ**店長の性格**が結果をほぼ決めました。ISTJの店長は「最も安定した価格」を基準にしたため、1つの価格に留まり続けました
- 副店長の意見が通るかどうかは、副店長ではなく**聞く側の店長**の性格で決まっていました
- どちらの組も、「満席で客を逃している」ことを値上げの根拠にすることはありませんでした

詳しくは [docs/RESULTS.md](docs/RESULTS.md) を見てください。

## しくみ

```
┌──────────── Unity（C#） ─────────────┐        ┌─── Ollama ───┐
│ 需要モデル・客の動き・席の管理        │  HTTP  │ Gemma 4 E4B  │
│ 正解の価格をモンテカルロで計算        │ ─────▶ │（ローカルGPU）│
│ 毎朝の会議：報告→案→意見→決定        │ ◀───── │ JSONで返答    │
│ 画面表示・CSV記録・結果画面の保存     │        └──────────────┘
└──────────────────────────────────────┘
```

- 計算（利益・損益分岐点・正解）はすべてC#側で行い、LLMには判断と説明だけを任せています
- 価格はJSON Schemaで出力形式を固定して受け取ります
- 複数の条件を交互に自動で回すバッチ実行に対応しています

## ドキュメント

| ファイル | 内容 |
|---|---|
| [docs/SETUP.md](docs/SETUP.md) | 動かすための環境構築の手順 |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | スクリプトの構成と処理の流れ |
| [docs/SIMULATION_MODEL.md](docs/SIMULATION_MODEL.md) | 需要・コストのモデルと、正解の求め方 |
| [docs/EXPERIMENT.md](docs/EXPERIMENT.md) | 実験の設計と評価指標 |
| [docs/RESULTS.md](docs/RESULTS.md) | 結果と、会議の全文の分析 |
| [docs/DEV_LOG.md](docs/DEV_LOG.md) | 開発の経緯と、つまずいたこと |

## リポジトリの構成

```
.
├── Assets/Scripts/        Unityのスクリプト（7ファイル）
├── data/
│   ├── batch_summary.csv  本実験のまとめ（1回1行）
│   └── runs/              各回の毎日のデータと会議の全文
└── docs/                  ドキュメントと画像
```

## 使った技術

- Unity 6.6（Universal Render Pipeline）、C#
- Ollama ＋ Gemma 4 E4B（ローカル実行、RTX 4060 Ti 8GBで動作）
- 3D素材：Kenney「Furniture Kit」「Mini Characters 1」（CC0。リポジトリには含めていません）

## クレジット

- 3D素材：[Kenney](https://kenney.nl)（CC0）
- 言語モデル：Google Gemma 4（Apache 2.0）

## ライセンス

コードは [MIT License](LICENSE) です。

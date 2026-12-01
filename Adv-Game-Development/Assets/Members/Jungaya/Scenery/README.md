# 境内の環境（仮モデル）とライティングの土台

GameScene の背景・ライティング・日周表現の土台です。モデルはすべて Unity のプリミティブで作った**仮モデル**です。デザイン班のモデルができたら、プレハブ単位で差し替えてください。

- 確認用シーン: `Assets/Members/Jungaya/Scenes/ShrineEnvironment.unity`（Play すると 60 秒で1日が回ります）
- 本体: `Prefabs/ShrineEnvironment.prefab`（地面・鳥居・灯籠・篝火・玉垣・森・遠景・ライティング一式）

## 座標（GameScene に合わせています）

| もの | 位置 |
|---|---|
| カメラ | (0, 5.3, 39)、下向き 31.7°、FOV 75 |
| 照準の基準点（ShootPos） | z = 38.73 |
| 近／中／遠の帯 | 基準点から 3–7m／7–12m／12–18m（参道の黒い線が 7・12・18m） |
| 客がいる範囲 | x = ±8.5、z ≒ 20.7〜36 |
| 客の出発点 | `MockDirector.toriiTransform` = CustomerSpawner (0, 1, 0)。鳥居は z = 5 なので、客は鳥居をくぐって入ってくる |

## 差し替えのルール

1. **客を隠さない**: 企画書 13章では、鳥居・提灯などの遮蔽物の向こうにいる客の輪郭は表示しません。なので、カメラから客の範囲までの視線上には物を置きません。
   - 背の高い物は `|x| ≥ 9.5` か、鳥居より奥（z < 7）に置く
   - 客の範囲の中の地面には、高さ 0.15m を超える物を置かない
   - 今の配置は、定位置と歩く経路（出発点から鳥居をくぐる区間を含む）の視線 約4000 本が、どの物にも当たらないことを確認済み
2. **ピボットは足もとの中心**、Y が上、1 単位 = 1m です。差し替えたあとも、プレハブの原点・向き・大きさを変えないでください。
3. **コライダーを付けない**: 地面の当たり判定は GameScene の Plane が受け持ちます。
4. **篝火**は `Flame`（灯ったときだけ表示）と `FireLight` の2つの子を残してください。`BonfireProgress` がこの2つを参照しています。
5. **灯籠の火袋**（`Hibukuro`）は夜に光ります。`DayCycleController.nightGlowRenderers` に入っているレンダラーの `_EmissionColor` を上書きする仕組みです。
6. **狐火**（`Prefabs/Kitsunebi.prefab`）は飾りです。子の `Wisp_xx`（ParticleSystem）1つが狐火1つで、`KitsunebiWisps` が置いた位置のまわりを漂わせます。動く幅は 0.35m なので、置き場所は `|x| ≥ 10` か鳥居より奥（z < 7）にしてください。色は輪郭5色（特に学業の青）とまぎれないよう、彩度を落とした青白（`Materials/Env_Kitsunebi.mat`）です。

## 地面のテクスチャとディテール

- 地面：`Textures/Env_Gravel_*`（玉砂利）、`Env_PathStone_*`（参道の石畳）、`Env_ForestFloor_*`（玉垣の外と鳥居の奥の林床）。どれもタイルできる絵で、`Materials/` の同名マテリアルに入っています。
- 濃淡：`Textures/Env_Bark_Detail`（幹）、`Env_Stone_Detail`（玉垣・狛犬・縁石）、`Env_Paint_Detail`（鳥居）は白に近いグレーの絵で、トゥーンマテリアルの色に掛け算されます。色を変えたいときはマテリアルの色のほうを変えてください。
- ディテール：`Prefabs/Details/` の岩・草・低木・飛び石・苔・落ち葉を、`ShrineEnvironment.prefab` の `Details` の下に並べています。位置・向き・大きさはシーンビューでそのまま動かせます。モデルを差し替えるときは `Prefabs/Details/` のプレハブの中身を替えてください。
- 「客を隠さない」ルールはディテールも同じです。`|x| < 9.5` かつ `z > 7` に置くのは高さ 0.15m 以下の物（`GrassShort`・苔・小石・飛び石）だけにしてください。背の高い草・岩・低木は玉垣ぞいから外側か、鳥居の奥です。
- 参道の距離の線（7・12・18m）が目地に紛れないよう、石畳の目地は線より明るく細くしています。

## 手水舎の仮の色（GameScene だけ）

デザイン班のモデル（`Members/Awaji/3DObject/FBX/cyouzuya.fbx`）にテクスチャが来るまでの仮の色です。元の FBX は触っていません。

- `Models/Cyouzuya_Parts`：元のメッシュを、木／屋根／石のサブメッシュに分けた複製です（高さと面の向きで分類）。GameScene 上のインスタンスで、メッシュとマテリアル（`Env_ShrineWood`・`Env_ShrineRoof`・`Env_ShrineStone`）を差し替えています。
- 本番のテクスチャが来たら、GameScene の `cyouzuya` で Mesh Filter と Materials の上書きを Revert すれば元のモデルに戻ります。

## おみくじ掛け・賽銭箱（GameScene だけ）

どちらもデザイン班のモデルを、GameScene の `ShrineEnvironment` の子に置いています。コライダーは付けていません。

- おみくじ掛け：`Assets/object/omikuzi_musubi/omikuzi_musubi.fbx` を2つ。`MockDirector` の `obstacles` に入っているので、動かすときはそのまま動かせば客が避けます。
- 賽銭箱：`Members/Awaji/3DObject/FBX/SAISENBOX_comp.fbx` を、スケール (7, 3, 5.5) で (0, 0.045, 42.13) に。参道の終わり、プレイヤー（カメラ）のすぐ手前です。
- おみくじ掛けは、客が立てる場所へのカメラからの視線を遮らないことを確認しています。賽銭箱は客の立てる場所（基準点から 3m 以上）より手前にあります。

## 手と御幣（GameScene だけ）

`ShootObject` の子に `OnusaVisual` → `FaceBack` → `Hand_Model_Anim01`（`Assets/Hand_Model`）の順で置いています。手のモデルの位置と大きさは GameScene_Awaji と同じです。

`ShootObject` は、マウスのときは照準のほうを +Z に、コントローラーのときはヨー 0 度付近（+Z が手前）に向きます。そのままだとマウスのときに御幣が手前を向くので、`OnusaVisualFacing`（`OnusaVisual` に付いている）が親の向きを見て 180 度まわしています。`FaceBack` は、手のモデルの正面が -Z なのを合わせるための固定の 180 度です。

## 自作メッシュをトゥーンで描くときの注意

`Toon/Toon` は法線とタンジェントが平行な面を真っ黒に描きます。タンジェントのないメッシュは既定で (1,0,0) が入るので、法線が ±X の面が黒くなります。`Models/` のメッシュには法線に直交するタンジェントを入れてあります。メッシュを作り直したときも入れてください。

## ライティング

- `DayCycleController`：1ヶ月（GameSession の 60 秒）を1日として、`Profiles/TimeOfDay_June_*` の朝(0)→昼(0.2)→夕(0.42)→夜(0.68)→翌月の朝 をつなぎます。
- 時刻で変えるのは**ライト・環境光・空・フォグだけ**です。輪郭は `AfterRenderingOpaques` で描かれ、ポストエフェクトがその上にかかります。ポストで暗くすると、夜に輪郭の明度まで落ちてしまいます（9章「必須情報の明度を変えない」）。
- ポストはプレハブに入れていません。シーン既存の `Global Volume (Bloom)`（`Mock/MockPostProcess`、視認性テストで調整済み）をそのまま使います。色や明るさを変えるエフェクト（Tonemapping・Color Adjustments・Vignette など）は、輪郭の5色まで変わるので足さないでください。
- `BonfireProgress`：篝火は月が変わるごとに1つずつ灯ります（8章「進行の可視化」）。セッションが始まる前は消えています。
- 天候（雨・風・雪）は別プロファイルを作らず、オーバーレイで重ねます（9章）。下の「天候オーバーレイ」を見てください。

## 天候オーバーレイ（雨・風・雪）

企画書 v8 9章の「追加」要素です。**ゲームの数値には何もしません**（付録B `WEATHER.OVERLAY` = 輪郭明度／弾道／弾速／入力閾値すべて 0）。戦術効果（雨の占有率・風のスポーン寄せ・雪の D 秒数）は T4 を通ってからなので、入れていません。

- `_Scenes/GameScene.unity` と `Scenes/TestGame.unity` には組み込み済みです（`ShrineEnvironment` の子の `WeatherOverlay`）。ほかのシーンに入れるときは、メニュー `Toufuku/Scenery/天候オーバーレイをシーンに追加`。
- 既定は `Lottery`（抽選）です。1ヶ月に2回（月の始めと、月のまん中）抽選します。1ヶ月目=晴／雨 50/50、2ヶ月目=晴／風 60/40、3ヶ月目=晴／雪 50/50（付録B `WEATHER.PROB`。**抽選率は仮値で承認待ち**）。
  - 学習の時間（0:00〜0:30）は晴のままで、競技が始まったときに、とっておいた抽選を引きます。
  - 計測プレイ（`PlaytestRandom` がシードを管理しているとき）は、同じシードなら同じ天候になります。
  - **晴だけにもどす**には、`WeatherController.mode` を `Manual`、`manualWeather` を `Clear` にします。
- 切り替えは 10 秒かけて遷移します（月が 60 秒のとき。GameScene のように月が 30 秒なら、抽選の間かくの 1/3 = 5 秒）。ご加護タイム中は見た目だけ晴になり、終わるともどります。時計はセッションの時計なので、ポーズ中と 3:00 以後は進みません。
- Play 中に `左Shift` を押しながら `F5` 晴 / `F6` 雨 / `F7` 風 / `F8` 雪 で、手で切りかえられます（エディタと開発ビルドだけ。次の抽選で上書きされます）。

| 部品 | すること |
|---|---|
| `WeatherController` | 天候を決めて、雨・風・雪の強さ（0〜1）を配る。`DayCycleController.Weather` にライト・環境光・空・フォグの補正を入れる |
| `WeatherParticles` | 雨粒・地面の波紋・雪・風に舞う葉・風のすじ。粒と絵は実行中に作る。夜は環境光に合わせて暗くなる |
| `WeatherStreamers` | 吹き流し（玉垣の外の柱2本）と、鳥居の紙垂。風の強さに合わせてなびく。晴でも立っている |
| `WeatherWindSway` | `CedarTree`・`Shrub`・`GrassTuft` で始まる名前の物を、足もとを軸に風下へゆらす |
| `WeatherGroundTint` | 地面（`Gravel`・`SandoPath`・`ForestFloor`・`Ground`）を雨で暗く（濡れ）、雪で白く（積雪）する |
| `WeatherAmbience` | 環境音（雨・風・雪）。素材が入っていなければ、実行中に作った音を鳴らす |

差しかえるとき：

- 環境音の素材は `WeatherAmbience` の `rainClip`・`windClip`・`snowClip` に入れます（ループする音）。
- 吹き流し・紙垂のモデルが来たら、`WeatherStreamers` を外して、モデルに `Fukinagashi`・`Shide` で始まる名前を付けます。`WeatherWindSway` がいっしょにゆらします。
- 吹き流しの柱は「客を隠さない」ルールどおり `|x| ≥ 9.5` に置いています（`polePositions`）。色は輪郭5色とまぎれないように、白と、彩度を落とした朱です。

輪郭を守るための決まり（6章「天候中も輪郭の明度・色・パターンを維持する」）：

- **ポストエフェクトで天候を作らない**（露出・彩度・Color Adjustments）。輪郭まで変わります。色の変化はライト・環境光・空・フォグの補正（`WeatherLook`）でやります。
- **粒は輪郭より先に描く**：`WeatherParticles` は粒を描画キュー 2500（不透明の最後）で描くので、粒はかならず輪郭の下になります。マテリアルを差しかえるときも、キューを 3000 にもどさないでください（`drawBeforeOutline`）。かわりに、空だけが見えている所（画面の上端）の粒は見えません。
- 粒は2層です。客がいる範囲より奥は濃く、カメラから客までの範囲はうすく少なくしています（9章「参拝客と輪郭の手前には濃い雨粒を描かない」）。
- 客が立つ範囲の地面（玉砂利・参道）は、雪でも白くしすぎないようにしています（`playAreaSnow`）。

## シーンへの入れ方

`Scenes/TestGame.unity` には組み込み済みです。GameScene へ入れるときも同じ手順です（`.unity` の同時編集になるので、チームと相談してから）。

1. `ShrineEnvironment.prefab` を置く。
2. 既存の `Directional Light` と `Stage_01` を消す（どこからも参照されていない）。
3. `Plane` は Mesh Renderer だけ無効にして、コライダーは残す。
4. `MockDirector.toriiTransform` と `Global Volume (Bloom)` はそのまま使う。

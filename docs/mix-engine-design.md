# 音のエンジンを 1 つにする・ミキサー・プラグイン（設計メモ）

2026-11-28・第1412。オーナーの目標「音楽ソフトウェアをひとつに統合するプラットフォーム」への最初の土台。
調査と実験は Lab `sessions/p1412/`（`split/split.mjs`）。実装は §6 の段 2 までと、段 3 の 2 つ目まで（`mix` の文法と再生の答え・第1415／エディタが mix を鳴らす・第1416＝§4.4）と、画面（第1417〜第1418＝§4.5）、エディタの言葉と文書（第1419＝§4.6）＝段 3 の 4 まで。その先は案で、§7 がオーナーに訊くこと。

## 0. オーナー決定（2026-11-28）

> ⚠️ **同日の後の会話で範囲が決め直された＝下の「範囲の決定（2026-11-28 後半）」が優先**。この節の最初の 3 行（DAW の機能を足していく・`pianoRoll`・プラグインを Lily# の中で鳴らす）はそれに置き換わった。

- ~~DAW の機能を Lily# に足していく。最終の狙いは、音楽ソフトウェアのすべて（かほとんど）を 1 つにまとめること。~~
- ~~ピアノロールは無くてもよいが、`score { }` の隣に `pianoRoll { }` を置く形は検討に値する。~~
- ~~**VST を作らないという決定（2026-10-18・`playback-design.md` §6「No VST, by design」）は覆す**＝プラグインを Lily# の中で鳴らす。~~
  MIDI 出力（同 §6）は残す。

### 範囲の決定（2026-11-28 後半・オーナーとの会話）

- **作らない**（オーナー）: リアルタイムの MIDI 入力（録る）・ピアノロール・オーディオの録音。
- **作る**（オーナー）: MIDI キーボードで音符を入力する（ステップ入力＝キャレットに書く）。外部の DAW が読める形の書き出し（ステム・DAWproject）。Lily# で完結できる操作は「ちゃんとした機能」で。
- **DAW と協業する形を軸にする**（オーナー「DAW と協業できるようにした方が、Lily# を小さく保てるし、ユーザーの利便性も上がる」）: VST3／CLAP の音源とエフェクト・本格的な EQ／コンプ・マスタリング・録音・オートメーションの曲線は DAW に任せる。**Lily# の中にプラグインのホストは作らない**（§5 の段 A・B は採らない）。
- **ネイティブの部分は別の拡張にする**（オーナー「Cantoria や Orecchiante のように別のエクステンションにすれば良い」）: 仮名「Lily# Link」＝DAW に挿すプラグイン（VST3／CLAP／AU）と、そのインストールと通信を受け持つ VS Code の拡張。Lily# 本体は拡張の exports の API（パートの音符・テンポの地図・変更の知らせ・歌声のステム）を約束として出し、Shosa の stems API と同じく文書と網で固定する。本体はネイティブのバイナリを持たないまま（`playback-design.md` §6 の方針は変えない）。
- **最終の目標は DAW 主導の再生**（オーナー「最終的には DAW 主導の再生を実現したい」）＝DAW の再生位置に Lily# Link が付いて行き、テキストの修正が次の周回で DAW の音源で鳴る。調べた範囲（2026-11-28・公式の資料は見つからず主にフォーラムと第三者の記事）では、**Dorico も MuseScore も実現していない**: Dorico は外部の同期に従えず、Dorico を主導にして第三者のプラグイン（TXL Timecode）で MTC と MMC を Cubase へ送る回避策は精度が粗く、テンポの変化に付いて来ない。MuseScore 4 は JACK の同期が無くなり、仮想 MIDI ポートで音符を送るだけ（Reaper 専用の第三者の ReaperSync がある）。Notion ↔ Studio One はファイルの受け渡し。⇒ 差別化になる。難所は同じく**テンポの地図を DAW に渡すこと**と DAW ごとの差（最初は対応する DAW を絞る）。
- **テンポの地図を DAW に渡す**（オーナー「着手して」2026-11-28）＝設計は `docs/daw-tempo-map-design.md`。原則: 共有する座標は秒でなく四分音符の位置（PPQ）・DAW のテンポの地図を Lily# のものに揃える（プラグインはホストのテンポを書けない＝読み込ませる）。**段 1＝テンポの地図の `.mid`（`lysc midi --tempo-map`・エディタの Export）は実装済み**。段 2〜4（Link の照合・DAWproject・DAW ごとの自動の書き込み）は同 §4。
- **Link は VST3 から作る・開発は REAPER・確かめは Cubase**（オーナー「その前提で良い」2026-11-29）: Cubase は 15 でも VST3 だけ（CLAP なし）、VST3 SDK は 3.8（2025-10）から MIT。Cubase での難所はテンポの受け渡しと DAW の準備（スクリプトが無い＝DAWproject で・Pro／Artist 14.0.20 から・Elements は非対応）と、Link の MIDI を音源へ渡す経路（LE では不可）。設計は `docs/daw-link-design.md`。
- **内蔵のリバーブは残す**（オーナー）＝§8 の 6b・6c は続ける（CLI・動画の書き出しでも響きが付く）。内蔵のトーンとコンプも §8 の案のまま（テキストで操作・ミキサーに出すのはリバーブのつまみだけ、が Claude の推し＝§8.4 の画面の行は未決）。
- **Claude の提案（未決・オーナーの確認待ち）**:
  - 先に MIDI 出力を DAW 向けに強める（オーナー「MIDI 出力の強化から着手して」2026-11-28）: **MIDI クロックと Song Position Pointer・`mix` の音量とパンを CC7／CC10 で＝実装済み**（形と実測は `playback-design.md` §6「For a DAW」・Lab `sessions/p1426/midi-clock`）。**パートのチャンネルの指定＝`part lead { midiChannel 3 }`（オーナー決定 2026-11-28・案 1）＝実装済み**（`PartHeaderDefaults.MidiChannel`・`MidiExporter.PlanChannels`・網 `MidiChannelTests`・`.mid`／MIDI 出力／MusicXML）。**残り**＝ポートの指定（16 チャンネルを超える人が出たら `midiPort`）・ループと A-B と Alt+M のクロック・Mac と Linux の実走。今でも仮想ポート（loopMIDI・IAC）で、プレビューの ▶ とステップキーの試し弾きが DAW の VST 音源でリアルタイムに鳴る（DAW 側のトラックが入力をモニターしていれば）。
  - Link では DAW が主導（プレビューの ▶ が DAW の再生をその位置から始め、ハイライトは DAW の位置に付いて来る）。歌声も Link が DAW のトラックとして出す。
  - 協業で価値の中心になる Lily# 側の仕事: アーティキュレーション→キースイッチの対応表・強弱の CC（CC1／CC11）・人間らしさ（タイミングとベロシティの揺らぎ・ルバート）・テンポの地図を DAW に渡す。

## 1. 今の音の経路（読んだ事実）

| 経路 | シンセ | 場所 | 音色 | 混ぜる所 |
|---|---|---|---|---|
| プレビューの再生 | spessasynth_lib（AudioWorklet） | webview | sf2・sf3・DLS | Web Audio のノード（`previewSynth.ts`・`audioPlayer.ts`・`previewHtml.ts`） |
| エディタの WAV／MP3／MP4・ステム | spessasynth_core（上と同じ中身） | 拡張ホスト（Node）・オフライン | 同上 | `audioRenderCore.ts` の `mixIn`／`mixInStereo` |
| `lysc wav` | MeltySynth（C#） | Core `Audio/WavRenderer.cs` | sf2 だけ | `WavRenderer` |
| MIDI 出力 | なし（OS のポート） | 言語サーバーのスレッド | 相手次第 | なし |
| Shosa | Lily# のステム | Shosa の webview | — | Shosa の `OfflineAudioContext` |

- プレビューとエディタの書き出しは、同じ音符の一覧（`lilysharp/playback`）を同じ `toEvents` で MIDI イベントにし、同じシンセへ渡す
  ＝**シンセはもう 1 つ**（2026-11-07「WAV はプレビューと同じ音」）。別の音は `lysc wav` だけ。
- **散らばっているのは混ぜる側**＝4 か所。エフェクトを足すと 4 回書くことになる。
- パートのフェーダーは**ベロシティ**を掛ける（`Practice.levels`・`playback-design.md` §6）。理由は「パートがチャンネルを共有しうる」。
  下げると音色も変わる＝ミキサーの音量ではない。歌声と録音のフェーダーは本物のゲイン。
- ミキサーの値（`Practice`）は頁の状態で、保存されない（`extension.ts` の `practiceState`・`stems-api-design.md`）。
- シンセは全パートを 1 本に混ぜて出す（`previewSynth.ts` の `synth.connect(this.master)`）。パートごとの線を持つのはステムだけで、
  パートごとに別のシンセで描いている（`renderPartSound`）。
- チャンネルは `.mid` と同じ 16（`MidiExporter.SplitIntoPartTracks`・`PlanChannels`）: 音高のあるパートは 15 まで、
  超えると同じ音色のパートが共有する。ドラムはどのパートのものもチャンネル 9。

## 2. 実験（Lab `sessions/p1412/split/split.mjs`）

spessasynth_core 4.3.22・MuseScore_General.sf3・44.1 kHz・128 標本ずつ。24 パート（チャンネル 0〜24、9 を除く）が
4 音の和音を 0.25 秒ごとに 20 秒（15,384 イベント・同時 350 声＝声の上限）。

| 問い | 結果 |
|---|---|
| パートごとに別の線で出せるか | 出せる。`processSplit(outputs, effectsLeft, effectsRight)` は好きな数のステレオの組を取り、`createMIDIChannel()` でチャンネルを 16 より増やせる。チャンネル 24 だけ鳴らすと出力 24 だけに音が出た（16 本に折り返さない） |
| 分けた線の和は元の音か | 同じ。`process()` の音との差は最大 4.8e-7（ピーク 0.757 に対し −124 dB）＝float の丸め |
| リバーブはどこに出るか | 全チャンネル共通の 1 本（effects）。乾いた音に対し −22.5 dB |
| 重さ | 混ぜて出す 8.0 倍速・分けて出す 7.8 倍速・分けて各パートにストリップ（3 バンド EQ・コンプ・ゲイン・パン）を通す 6.5 倍速 |

- ⚠️ 速さは静かな窓の計測ではない（full のテストと並走）＝桁だけを読む。声の上限に張り付いた形で実時間の 6 倍以上＝
  AudioWorklet で回す余裕はある（Worklet での実測は §6 段 2 で）。
- ⚠️ spessasynth_**lib** の Worklet は 16 本の出力に折り返す（型定義 `_outputCount = 16`）＝17 パート以上を 1 本ずつ出すには、
  core の `processSplit` を自前の Worklet で回す。
- 使える材料: チャンネルごとの `setDrums`（ドラムのパートも自分のチャンネルを持てる）、`reverbGain`・`chorusGain`・`effectsEnabled`。
- **チャンネルごとの `gain`（0〜・1 が 100%）と `pan`（第1414 で実測・Lab `p1414/gain/gain.mjs`）**: gain は乾いた音とリバーブへの送りを同じ比で動かす（0.5 でどちらも −6.02 dB・2 で +6.02 dB・0 で無音）。鳴っている音にもすぐ効く。pan は等パワーで、0 は何もしない。
- ⚠️ **訂正（第1414）**: 上の表は、作ったチャンネル（16〜24）がほぼ無音のまま測っていた。`createMIDIChannel()` で作ったチャンネルはコントローラが全部 0（音量も 0）で、ドラムの印も番号に関係なく立つ。`reset()` を呼ぶと普通のチャンネルになる（9 mod 16 がドラム・Lab `p1414/gain/newch.mjs`）。reset を入れて測り直した値（`p1414/gain/split2.mjs`）: 差 −121.3 dB、6.8 倍速・6.3 倍速・5.4 倍速。結論は変わらない。
- ⚠️ **spessasynth_lib 4.3.14 は、足したチャンネルを 2 回数える**（頼んだときと、Worklet が作ったと言ったとき）＝`midiChannels.length` は Worklet より先へ進む。それを信じて 2 回目に足すと数が足りず、Worklet に無いチャンネルの音で全部の音が止まった（ブラウザで実測・Lab `p1414/browser`）。数は `PreviewSynth.channels` が自分で持つ。

## 3. 設計: 何でも「線」にして 1 つのミキサーで混ぜる

```
 .lys ──サーバー──▶ 音符の一覧 ＋ ミックスのグラフ（JSON）
                         │
     ┌───────────────────┼─────────────────────┐
  サウンドフォント     歌声（Cantoria）    プラグイン（§5）     録音
  （パートごとの線）   （WAV の線）        （WAV の線→後で生）  （線）
     └───────────────────┴──────────┬──────────┘
                              mixCore（1 つの実装）
                                     │
                    プレビュー（Worklet）／書き出し（Node）／Shosa
```

- **線（bus）**: 1 パート 1 本。サウンドフォントのパートは自分のチャンネルを持つ（プレビューと書き出しでは 16 の制限を外す。
  `.mid` と MIDI 出力は今のまま）。歌声・録音・録音のパート・プラグインで描いた音も同じ「線」。
- **mixCore**: Float32 のブロックを受けて、線ごとのストリップ（ゲイン・パン・ミュート・ソロ・インサート）、センド、マスターを処理する
  純粋な TS（DOM も Web Audio も使わない＝`playbackCore.ts` と同じく node の網で試せる）。
  - プレビュー: 1 つの AudioWorklet の中で、シンセ（core）の `processSplit` の直後に回す。歌声と録音も同じ Worklet に入れる。
  - 書き出し: `renderNotes` が `processSplit` の線を mixCore に通す（**段 1・第1413 で実装**: `src/mixCore.ts`・`ChannelMix`）。
    ステムは今のまま、パートごとに別のシンセで描く（リバーブは共通の 1 本なので、1 回で描くとパートのリバーブを分けられない）。
  - Shosa: 同じモジュールを渡せる（ステムの API は今のまま・`stemsVersion` は上げない）。
- **フェーダー（段 2・第1414 で実装）**: ベロシティをやめ、パートの線の gain にした（CC 7 ではなくシンセのチャンネルの `gain`＝200% まで素直に届く）。
  - 音符はベロシティを保ち、線の値を持つ（`PlaybackNote.A`・`practiceNotes` の `lines`）。再生する側（`PreviewSynth.play`・`renderNotes`）が track ごとに自分のチャンネルを割り当て（`linesOf`／`onLines`）、`toEvents` が頭で `gain` を送る。
  - 線の割り当て: 音高のある線は 0 から（各 16 の 10 番目と試し弾きの 15 を飛ばす）。ドラムの音は track ごとに 16 より上のドラムのチャンネル（25・41・…）。9 は track の無い音（メトロノーム・カウントイン）に残す＝パートのフェーダーで動かない。
  - **ドラッグ中も聞こえる（オーナーの依頼 2026-11-28）**: フェーダーの `input` で、鳴っている線の gain（`Player.setLevel`）と歌声の GainNode をその場で変える（`liveLevels`＝1 コマに 1 回・動いた線だけ・音符は並べ直さない）。離したとき（`levelsChanged`）も線が鳴っていれば並べ直さない＝弾き直しが無い。0% をまたぐときだけ従来どおり並べ直す（0% のパートの音符は一覧に無い・0% の歌声は楽器に譲る）。再生を始めるたびに今の値を線に言い直す（`applyLevels`）ので、並べ直さなかった一覧を seek で鳴らしても値は合う。ブラウザで実測: 鳴っている音が 50% で −6.1 dB・200% で +5.8 dB・戻して 0。
  - MIDI 出力とオシレーターの代役は線を持たない＝今までどおりベロシティ（ページの `practiced()` が切り替える）。`.mid` は変わらない。
  - 実測: 100% はサーバーのチャンネルで鳴らした音と同じ（−135.5 dB）・50% はそのパートだけがちょうど半分（Lab `p1414/lines/lines.mjs`）。ブラウザの Worklet でも 50% −6.1 dB・200% +6.1 dB・ドラムの線 25 と 41・17 本目の線・リセット後の 9 と試し弾きが鳴る（Lab `p1414/browser/run.mjs`＝ヘッドレスの Edge）。実物の VS Code のプレビューでは未確認（`MANUAL-CHECKS`）。
- **リバーブ**: 当面はシンセの内蔵（共通の 1 本）のまま。インサートは送りの後に掛かるので、EQ を掛けてもリバーブの音は変わらない
  ＝段 3 で、自前のセンドのリバーブに替えるかを決める（音が変わるので耳で）。
- **ミックスのグラフ**: サーバーが `lilysharp/playback` の答えに載せるデータ。線の一覧（名前・種類・チャンネル）と、ストリップの値。
  これが将来のネイティブのエンジン（§5 段 B）への入力にもなる＝境界をデータに固定する。

## 4. 言語と画面: `mix`（案・2026-11-28 オーナーの指示で設計）

オーナーの指示: `mix <name> { }` と書ける・score の中から参照できる・プレビューでも score と同じように選べる・
意味が一貫していて誤解を招かない UI。

### 4.1 文法＝`fonts`・`paper`・`layout` と同じ形（5 つ目の項目）

> ⚠️ **第1423（2026-11-28）で変わった＝§4.8**: 名前なしの `mix { }` は禁止（エラー）・ファイルの既定の mix は無い。下の例と表のうち「名前なし」の行は古い。

```
mix {                       // 名前なし＝ファイルの既定
  melody  volume -3dB  pan 20L
  bass    volume +2dB
}

mix stage {                 // 名前つき
  melody  volume 0dB  reverb 40
  drums   volume -4dB
}

score        { staff melody  tab bass }
score live   { mix stage  staff melody  tab bass }
score lesson { mix stage { bass volume +6dB }  tab bass }
```

| score の中の書き方 | 意味 |
|---|---|
| （書かない） | 名前なしの `mix { }`。それも無ければ書いたとおりの音 |
| `mix stage` | 名前つきの参照 |
| `mix stage { … }` | 参照して、その場で一部を上書き |
| `mix { … }` | ファイルの既定に、その場で上書き |

- 解決の規則は `anonymous-blocks-design.md` §2 のまま（`mix NAME { … }` は名前なしを経由しない・同じ項目の 2 回目は警告）。
- 行はパートの名前で始める。歌声は `voice <part>`、録音は `recording`（⚠️ 2026-11-30 から `audio`＝§4.18）、score の音全体は `score`（⚠️ 2026-12-01＝§4.19）。
- 単位は数字にくっつける（`210mm` と同じ約束）: `-3dB`、`20L`／`20R`。
- mix は score をまたいで共有する＝その score が鳴らさないパートの行は黙って無視する。ファイルに無い名前はエラー。
- CLI は score の mix を使い、`--mix NAME` で替える（`--score` と同じ形）。

**実装した形（第1415・Core）**＝規則の全文は `GRAMMAR.md` §2.7、読み取りは `Semantics.MixPlanReader`、網は `MixBlockTests`。上の案から Claude が決めた点（違えば直す）:

- `mix` は予約語にしない（歌い手の設定 `mix.Sweet` がある）。`capo`・`chordShapes` と同じく、トップレベルと score の項目の先頭の語として読む。名前は `mix` と同じ行に書く。
- 行は語で切る（改行ではない）＝設定でない語が次の行を始める。コード行の音は `chords NAME`（名前なしは `chords` だけ）、名前のない part は `part`。
- 設定は `volume`（−60dB〜+6dB・小数 1 桁・**−60dB はフェーダーの底＝無音**）と `pan`（`1L`〜`100L`・`1R`〜`100R`・真ん中は `C`）の 2 つだけ。`reverb` はセンドのリバーブ（段 3 の残り）と一緒に入れる。
- 名前つきの mix をどの score も指していなくても警告しない（プレビューの選択欄と `--mix` が選べる）。
- 再生の答え（`lilysharp/playback`）に `Mix`＝`{ Name, Own, Names, Lines[{ Kind, Name, Track, Volume, Gain, Pan }] }`。`Track` は答えの `Parts` の名前（コード行は `NAME (chords)`）。頼み側の `MixName` は試聴（その名前の mix だけ）。エディタが読む形は §4.4（第1416）。

### 4.2 プレビュー＝保存されるものと、聴くための道具を分ける

> ⚠️ **第1423 で変わった＝§4.8**: `(Default)` のフェーダーは保存しない（Listen 側）・「最初に動かしたとき名前なしの `mix { }` を作る」は無くなった。

今のパネルには性質の違う 2 種類が混ざっている。見出しで分ける。

| 区分 | 中身 | 保存 |
|---|---|---|
| **Mix** | 音量・パン・リバーブ・エフェクト | テキストに書く（曲の一部） |
| **Listen** | テンポ %・メトロノーム・Count-in・ソロ・一時ミュート・score に無いパート | 保存しない（今の `Practice`） |

- **選び方は score と同じ**: ミキサーのパネルの先頭に選択欄。`(Default)` と名前つきの mix が並ぶ。初期値はいつも「その score が指す mix」。
- **別の mix を選ぶのは試聴**: score のテキストは変わらない。その間は「試聴中: stage」と **Use in This Score**（score に `mix stage` を書く）を出す。
  score を切り替えると、その score 自身の mix に戻る。
- **フェーダーは選ばれている mix のブロックを書き換える**。値が score の中の上書きから来ている行は、その上書きを書き換える。
  名前つきの mix を複数の score が使っているときは欄に「stage（2 つの score が使用）」と出す。
- mix が 1 つも無いファイルでは、最初にフェーダーを動かしたときに名前なしの `mix { }` を作る。
- プレビューからの書き出しは選択中の mix（聴いているとおり）。
- オートメーション（音楽の中に書く印）とグルーヴは、この頁の後（別の設計）。

### 4.3 オーナー決定（2026-11-28）

1. ミュートは保存しない側（Listen）に置く。 ⚠️ **同じ日のうちに改めた＝§4.12**: 行のオン／オフは mix に書く（`on`／`off`）。ソロ・All・Play は Listen のまま。
2. パンの書き方は `20L` / `20R`（`pan 20L`）。
3. mix の選択欄はミキサーのパネルの先頭に置く。

### 4.4 エディタが mix を鳴らす（第1416・段 3 の 2）

Claude が決めた点（違えば直す）。画面はまだ無い＝フェーダーは 100% のまま、その下で mix が掛かる。

- **音量**: 線は「フェーダー × mix の gain」で鳴る。200% × `+6dB` は 4 倍。どちらかが 0 なら無音で、フェーダーの 0% と同じ扱い（音符は一覧から外れ、歌声は楽器に譲る）。
- **パンの法則は 1 つ**＝シンセのチャンネルの `pan`（§2 の実測: 真ん中は何もしない・片側いっぱいで自分の側が +3.01 dB、逆側は無音・半分で +2.32／−5.33 dB）。
  - パートとコード行: チャンネルの `pan`（音符の `X`・`toEvents` の `pan`）。プレビューも書き出しも同じイベント。
  - 歌声・録音・score の音全体: 同じ 2 つの係数（`playbackCore.panGains`）を左右に掛ける（プレビューは `webview/masterBus.ts` の `panStage`、書き出しは `mixIn`・`mixInStereo`・`setFile`）。
  - ⚠️ シンセのリバーブは共通の 1 本で、パンされない＝片側いっぱいでも逆側に −20 dB ほど残る（センドのリバーブを作る段 3 の 6 まで）。
- **渡し方**: 答えの `Mix` を拡張が線ごとの表にしてページへ渡す（`playbackCore.mixLevels`→`playbackData` の `mix`: `parts` は答えの `Parts` の名前、`voices` は歌うパート、`recording`、`score`）。`{}` は「何も決めていない」＝全部の線に真ん中と言い直す（消した `pan` がシンセに残らない）。
- **再生中の書き換え**: gain と pan は鳴っている線にその場で届く（`applyLevels`・`Player.setPlace`）。無音との境をまたぐときだけ、そこから弾き直す。
- **マスター**: ページの音（シンセ・歌声・録音・オシレーター）はどれも 1 本のバス（`masterBus`）を通って出る。その音量とパンは聴き手の Master（§4.19）＝mix には書かず、書き出しにも掛けない（書き出しはファイル全体を自分の音量に揃える＝`fileLevel`）。
- **書き出し**: サーバーが job ごとに `Mix` を載せる（`PlaybackExport.Mix`）＝書き出すテキスト自身の mix で、プレビューが開いていなくても掛かる。ステム（`stems-api-design.md`）には掛けない（混ぜる前の線）。
- **MIDI 出力とオシレーター**: gain はベロシティ（フェーダーと同じ）、パンは無い。`.mid` と `lysc wav` は変わらない。
- **未**: 頼みの `mixName`（試聴）は選択欄と一緒に段 3 の 3。score に無いパート（Extra）をミキサーで鳴らしたときに mix の行が当たるかは未確認。
- **確かめ**: 網（`playbackCore.test.ts`「the file's mix under the practice menu」・`previewLiveLevels.test.ts`・`audioRenderCore.test.ts`・`ExportRequestTests`）。毒 21 本赤（Lab `p1416/poisons.ps1` の 20 本と C# の 1 本）。本物のシンセの書き出し（`p1416/export/pan.mjs`: `-6dB` が −6.00 dB・`100L` が +3.00／−21 dB・`+6dB` × 50% が −0.02 dB）。ヘッドレスの Edge（`p1416/browser`: Worklet の線の pan・再生中の `setPlace`・`panStage`・バス）。実物の VS Code は未実行（`MANUAL-CHECKS`「`mix { }` が聞こえる」）。

### 4.5 ミキサーが mix を書く・mix を選ぶ（第1418・段 3 の 3）

> ⚠️ **第1423 で変わった＝§4.8**: `(Default)` は「mix なし」で保存しない・New… は Save／Duplicate になった・mix の無いファイルに名前なしの `mix { }` を作らない。

§4.2 の案を実装した形。細部は Claude が決めた（違えば直す）。

- **Mix のグループ**（Tempo の下・畳まない）: 選択欄、**Use in This Score**（試聴中だけ出る）、**New…**、Master の行。
- **選択欄**: `(Default)`（ファイルの名前なしの mix）と名前つきの mix。その score が指すものに「— this score」と付く。初期値はいつもその score の mix。別のものを選ぶと**試聴**＝その mix で鳴り、フェーダーとパンはその mix のブロックを書く。score のテキストは変わらず、下に「Trying stage — …」と出る。score かファイルを切り替えると自分の mix に戻る。選んでいた mix が消えたら自分の mix に戻る。
  - サーバーへは頼みの `mixName`（`requestPlayback`・`requestParts`・書き出し）。`(Default)` はそのままの綴りで渡す（`MixPlanReader.DefaultChoice`＝mix の名前は識別子なので衝突しない）。
- **Use in This Score**: score の `mix` の項目の名前を書く。項目が無ければブロックの先頭に `mix NAME`（項目が行ごとに書いてあるスコアでは自分の行に）。`(Default)` へ戻すときは名前を消す（項目が上書きの行を持っていればそれは残る）。`score` ブロックの無いファイルでは断る。
- **New…**: 名前を訊き（VS Code の入力欄）、いま聴いている mix の行を写した `mix NAME { }` を、最後の mix の後ろ（無ければ最初の score の上）に書く。書いたらその mix が試聴中になる＝元の mix に触らずにいじれる。既にある名前・識別子でない名前・`volume`／`pan` は断る。
- **フェーダーとパン**: 行ごとに 1 組（パート・コード行・歌声・Recording・Score＝§4.19。Master は聴き手のもの）。動かしている間はその値で鳴り（ページの `rawMix` に先に入れる）、離すと `lilysharp/mixEdit` の編集を文書に当てる＝1 回の「元に戻す」で戻る。歌声の行はパートの行（`voice PART`）なので、同じパートの歌い手の行は一緒に動く。録音の「パート」（Orecchiante のステム）のフェーダーは mix の線ではない＝保存しないまま。
- 書けなかったとき（`using` で読んだファイルの mix・閉じていないブロック・打っている最中に版がずれた）は理由を出して、フェーダーをテキストの値に戻す。
- **書き出し**は試聴中の mix で鳴る（`ExportParams.MixName`・1 つの score の書き出しだけ。全 score の書き出しは各自の mix）。
- **Reset Listening**（2026-12-01 まで Reset All）は名前つきの mix に触らない（§7 の 6）。保存しないフェーダーの値（`practice.levels`・`voiceLevels`）はページから消した（2026-12-01・誰も書いていなかった）。`playbackCore` の `Practice.levels`／`voiceLevels`・`levelOf`・`LEVEL_MAX` と書き出しの読み手（`practiceNotes`・`practiceSummary`・`exportPreview.ts` の声の gain）も同日に消した＝行の音量を決めるのは mix の行（`mixGain`）だけ。
- **未**: 「stage（2 つの score が使用）」の表示。Mix／Listen の見出し（グループの名前は Tempo・Mix・Score・Recording のまま）。mix の削除と名前の変更（テキストで）。
- **確かめ**: 網（`MixEditorTests`・`ExportRequestTests`・`previewLiveLevels.test.ts`）、毒 18 本赤（Lab `p1418/poisons.ps1`。緑の 1 本は効かない上限の保険）、**実物の VS Code で 16 項目**（Lab `p1418/vscode-e2e`: ページのスクリプトにエラーなし・答えの mix と一覧・フェーダー・選んだ mix への書き込み・Use in This Score・New… と 1 回の元に戻す・断りの文）。⚠️ その試験はページのボタンを押していない（ページの頼みを拡張へ直に渡している）＝見た目と手触りは `MANUAL-CHECKS`「ミキサーが mix を書く」。

### 4.6 エディタの言葉（第1419・段 3 の 4）

補完・ホバー・色は 1 つの読み（`MixPlanReader.WordsOf`＝`Rows` と同じ歩き）の上に立つ。Lsp の家は `LilySharpLanguageServer.Mix.cs`、網は `MixEditorWordsTests`。細部は Claude が決めた（違えば直す）。

- **補完**:
  - トップレベルの `mix ▮`: 形の一覧＝`{ }`・全パートとコード行を `0dB` で並べた `{ … }`（受け入れても音は変わらない）・`NAME { }`。
  - score の中の `mix ▮`: 名前つきの mix と `{ }`（ファイルの mix の上に重ねる行）。
  - ブロックの中: 開いている行がまだ書いていない設定（先頭）→ まだ行の無い線（パート・`chords`・`voice`・`audio`・`score`）。`chords` はコード行があるとき、`voice` は歌詞か `singer` があるときだけ出す。
  - `volume ▮`: dB の一覧（各行に「書いた音量の何 %」）。値は符号で始まるので、項目は打ちかけの語まるごとを置き換える（`-3` が `--3dB` にならない）。`pan ▮`: `C`・`20L`・`20R`…。
  - `voice ▮`／`chords ▮`: パート／名前つきのコード行。名前の無いパート・コード行のファイルでは設定が続く。
  - `mix` という語はトップレベルの一覧と score の項目の一覧（コンパイラの予約語の列の後ろ）に出る。予約語ではないので、`part mix {`・section の `mix { }`・`staff mix` はブロックと読まない（パーサーと同じ）。
- **ホバー**: `mix` と名前＝どの mix か（score の中では鳴る行の一覧、名前つきの宣言では使っている score）。行の語＝何の線か。設定と値＝取る値、値が何 % に当たるか。
- **色**:
  - semantic tokens: ブロックは読み手の語で塗り、字句は歩かない（`-3dB` は字句では 3 つ）。`mix`・線の語・設定＝キーワード、読めた値＝数、パートとコード行の名前＝ファイルにあるものだけパートの色、mix の名前＝宣言と、宣言のある名前への参照（section と同じ型＝文法の layout の名前と同じ色）。
  - TextMate: `mix-block`（begin/end の区画）。サーバーが答える前でも、中が音符の色にならない。`part mix {` は開かない。section の中の `mix { … }`（mix という名前のパート）は区画に取られるが、semantic tokens が塗り直す。
- **スマート入力**: mix の中の打鍵は今のままで書き換わらない（Lab `p1419/type-mix.js`＝`-3dB`・`20L`・`C`・1 文字のパート名）。
- **未**: mix の名前の定義へ移動・名前の変更（layout・paper・fonts にも無い）。`recording` はいつも出す（隣に録音があるかは見ていない）。打っている途中で一覧が閉じるかは実物の VS Code の動き＝`MANUAL-CHECKS`「`mix { }` の補完・ホバー・色」。

### 4.7 `lysc wav` もエディタの音で（オーナー決定 2026-11-28・第1420・段 3 の 5）

**決定**: `lysc wav` は Node の描画（エディタの WAV と同じ `audioRender.ts`＝spessasynth と mix）を呼ぶ。理由（オーナー）: 「良い音が出せた方がユーザーはうれしい。lysc は Marketplace から VS Code の拡張としてまとめて配ることが多い」。比べた案は MeltySynth のまま mix だけ効かせる形＝音がプレビューと違う・sf2 だけ・混ぜる実装が 2 つ残る（エフェクトとプラグインで差が開く）。

**実験（Lab `sessions/p1420/node-render`）**＝拡張の外で同じ描画が動くか。

| 問い | 結果 |
|---|---|
| `audioRender.ts` は VS Code なしで動くか | 動く。依存は `fs`・`path`・spessasynth_core・lamejs だけ。esbuild で 1 ファイル 910 KB（`render-cli.js`） |
| 素の Node で | Node 24: 10 秒の曲（4 パート・sf3）が全部で 0.45 秒 |
| VS Code の実行ファイルを Node として | `ELECTRON_RUN_AS_NODE=1 Code.exe render-cli.js …` で同じファイル・0.49 秒 |
| mix は掛かるか | `melody volume -6dB pan 60L` だけの score: 左 −10.7 dB・右 −20.2 dB（mix なしは −11.0／−11.0）。音量はファイルの音量合わせ（`fileLevel`）で消える＝設計どおり |
| 音符の一覧はどこから | 言語サーバーの `lilysharp/export`（`playbackOnly`）の答え＝`PlaybackOf`（Lsp）。実験は stdio でサーバーに訊いた（`get-jobs.mjs`） |

**形（案。細部は Claude が決める・違えば直す）**

1. ✅ **音符の一覧の家を Core へ**（第1421）: 家は `LilySharp.Core/Playback`＝読みは `ScorePlayback.Of`・`MixOf`・`RowsOf`、型は `PlaybackAnswer.cs`。Newtonsoft の属性は型の `ShouldSerializeX`（Newtonsoft の慣習・参照は要らない）に替えた。⚠️ 言語サーバーの通信は null を 1 つも送らない（StreamJsonRpc の formatter の設定）＝通信で効くのは `PlaybackNote.E` だけで、ほかの null の印は `JsonConvert` で読む網のため。網は `PlaybackWireTests`（formatter のシリアライザで文字列を固定）。以下は着手前の文: `PlaybackOf`・`MixOf`・`RowsOf`・`MetronomeBeats` と答えの型（`PlaybackNote`・`PlaybackBeat`・`PlaybackMix`・`PlaybackExport` ほか）は Lsp にある。lysc は Core しか参照しない＝Core へ移す（中身は Core の `MidiExporter` の上に立っていて、Lsp のものは使っていない）。⚠️ 型には Newtonsoft の属性（null や既定値を送らない）が付いていて、Core は Newtonsoft を参照しない＝属性を Core に持ち込まずに同じ JSON を出す形を先に決める（プレビューの答えの大きさは打鍵の値段）。音を変えない移動＝網は今の `ExportRequestTests`・`playback` の網がそのまま門。
**できた形（第1421・下の 2〜5 の案との違い）**

- **スクリプト**: `src/lyscRender.ts`（入口）と `src/lyscRenderCore.ts`（頼みを `AudioJob` にする純粋な部分・網 `test/lyscRenderCore.test.ts`）。esbuild の 3 つ目の入口で `out/lysc-render.js`（934 KB）。
- **置き場**: lysc の隣か、lysc のフォルダの隣の `out`（拡張では lysc が `server/`、スクリプトが `out/` ＝VSIX と `Deploy-Lsp.ps1` は今のままで届く）。`LILYSHARP_RENDER_SCRIPT` が名指せばそれ（ビルドの木と網）。lysc の zip には `release.yml` の `cli` の脚が入れる（LGPL の本文も。lamejs がスクリプトに入っているので）。
- **頼み**: `Core/Audio/NodeRender.cs` が一時ファイルに書く JSON（`SoundFont`・`Format`・`Jobs`＝`OutputPath`・`Notes`・`Parts`・`Mix`・`Voices`）。答えは終了コードと stderr の 1 行だけ。長さは書かれた WAV のヘッダから読む。
- **C# がすること**（`ScoreExport.WavByTheEditorsRenderer`）: `--order`・`--tempo`・「声が歌うパートの音符を抜く」を export に当ててから `ScorePlayback.Of(…, played: midi)` で一覧にする。声の前置き（最初の子音）は C# が測り、音符と声を一緒に後ろへずらす。声は 32 bit float の WAV にして渡す。mix が無音にした声は歌わせず、楽器が残る（エディタの書き出しと同じ）。
- **スクリプトがすること**: 混ぜること全部（線の音量とパン・声の音量とパン・score の行・ファイルの音量）＝実装は 1 つ。
- **Node が無いとき**: MeltySynth で書き、stderr に 1 行（終了コード 0）。`--mix`・`.sf3`・DLS は理由つきで断る。`--node` や `LILYSHARP_NODE` が名指したファイルが無ければエラー（PATH の node に黙って替えない）。
- **確かめ**: 網（`NodeRenderTests` 16 本・`PlaybackWireTests`・TS 4 本）、毒 19 本赤（Lab `p1421/poisons2.ps1`）、実物（Lab `p1421/wav`: `.sf3` で `melody volume -6dB pan 60L` が左 −10.68／右 −20.24 dB＝第1420 の実験と同じ値、`--mix loud` は −11.02／−10.96 dB、VS Code の `Code.exe` を `--node` にしても同じ値）。⚠️ Node のある脚でしか通しの網は走らない（CI の C# の脚は Node の描画を通らず戻る＝この PC では走って毒で赤くなる）。
- **未**: `lysc mp3`。`lysc wav` を拡張の中から呼ぶ道具に `--node <Code.exe>` を渡すこと（今は PATH の node を探す）。録音（`recording` の行）は lysc では混ぜない。

2. **描画のスクリプト**: `editors/vscode/src/lyscRender.ts`（esbuild の 2 つ目の入口）→ 1 ファイル `lysc-render.js`。入力は JSON（job の列・サウンドフォント・形式）。やることは拡張の「プレビューを開いていない書き出し」と同じ＝`exportPlan(notes, parts, beats, null, extra, mixLevels(mix))` → `renderAudioFiles`。置き場は lysc の隣（拡張の `server/` と、lysc の配布物）。
3. **`lysc wav`**: 隣に `lysc-render.js` があり Node が見つかれば（`--node`・`LILYSHARP_NODE`・PATH の `node` の順）それで描く。無ければ今の MeltySynth で描き、stderr に 1 行そう言う（終了コードは成功）。sf3 と DLS は Node のときだけ読める（無いときの断りの文は今のまま）。`--mix NAME`（`--score` と同じ形）。`--singer` の声は job の `Voices` に WAV のパスで渡し、混ぜるのは Node 側（`WavRenderer.RenderWithVoices` は簡易の音の側に残る）。
4. `.mid` は mix を読まないまま（`--mix` は `wav` だけ）。`lysc mp3` は同じ道で足せる＝別に決める。
5. **確かめ**: C# の網（job の JSON の形・`--mix`）・TS の網（スクリプト）・通しの 1 本（Node のある脚で `lysc wav` → 左右の比）。配布は `release.yml` の 2 か所（lysc の zip・拡張の `server/`）と `Deploy-Lsp.ps1`。

**訊くこと（急がない）**: 端末から lysc を打つ人には Node が要る（無ければ簡易の音）＝`lysc wav --help` と CHANGELOG にそう書いた（第1421）。それだけでよいか。拡張の中から呼ぶ道具は VS Code 自身を Node として使える。

### 4.8 mix には必ず名前・Default は保存しない（オーナー決定 2026-11-28・第1423）

**オーナーの指示**: 名前なしの `mix { }` を書くことは禁止。ミキサーの Default の mix は lys に保存せず、一時的なものとして扱う。New… は、Default を選んでいるときは **Save**＝まだ使っていない一意の名前を自動で付けて lys に保存し、今の score にも mix の行を足す。名前つきを選んでいるときの動作は Claude が検討（下の「Duplicate」＝案を見せて実装した・違えばそこだけ差し替える）。

**言語**
- トップレベルでも score の中でも、名前の無い `mix { … }` はエラー **LYS9211**（パーサーが `mix` の語に出す。ブロックは今までどおり読む＝行の色・検査は効く）。どの score もそれでは鳴らない。
- ファイルの既定の mix は無い。score は自分の項目が名指す mix（`mix NAME`・`mix NAME { 上書き }`）で鳴り、項目が無ければ**書いたとおりの音**（`MixPlan.Empty`）。`MixPlanReader.FileDefault`／`FilePlan` は消した。
- `(Default)`（`MixPlanReader.DefaultChoice`）は「mix なし」を選ぶ綴りのまま残る（プレビューの選択欄・`mixName`）。
- 補完は `NAME { }` と `NAME { … }`（最初のタブストップが空いている名前 `mix1`）。score の中は名前だけ。

**ミキサー**
- **mix なしで聴いているとき**（`(Default)` を選んだ・score が mix を名指していない）: フェーダーとパンはページが持つ一時の値（`previewHtml.ts` の `tempMix`＝`rawMix` と同じ形）。その場で鳴り、どこにも書かない。score かファイルを切り替えると消える。**Reset Listening で戻る**（Listen 側＝ファイルと違うものとしてミキサーのキーを光らせる。名前つきの mix には今までどおり触らない・`transport-mixer-design.md` §18）。プレビューからの書き出しはこの値で鳴る（`PracticeState.mixNow`→`mixOfLevels`）。
- **Save**（mix なしのとき）: `lilysharp/mixEdit` の `action: "save"` に動かした行（`strips`）を付ける → サーバーが `mix mix1 { … }`（`MixPlanReader.FreeName`＝`mix1`・`mix2`…の最初の空き）を最後の mix の後ろ（無ければ最初の score の上）に書き、表示中の score に `mix mix1` を書く（上書きの行つきの項目は丸ごと置き換える＝聴いていたのはフェーダーだけ）。`score` ブロックの無いファイルでは mix だけ書いて試聴にする。
  - **書くのは書いたとおりと違うものだけ**（2026-12-01・オーナー要望）: 音量は 0dB でないときだけ・パンは C でないときだけ（どちらも行の綴りで比べる＝0.1dB・1%）・on／off は score のとおりでないときだけ。何も残らない行は書かない（動かして戻した行は Reset Listening の `tempMixDiffers` と同じく「違わない」）。絞るのはページ（`tempStrips`）＝`(Default)` の Save が送るものだけを絞り、サーバーの `MixEditor.Save` は手を入れない。Duplicate は聴いている mix の行をサーバーが写すので、手で書いた `volume 0dB` もそのまま残る。全部が残らないときは今までどおり（中身の無い `mix mix1 { }` を書き score が名指す＝特別な知らせは無い）。
- **Duplicate**（名前つきのとき）: 同じ `save`。聴いている mix（score 自身のものなら上書きの行も載せた結果）を、名前に番号を付けて写す（`stage`→`stage2`→`stage3`）。写しを選択状態（試聴）にし、**score の行は変えない**（向け直すのは Use in This Score の 1 押し）。
  - 理由: 名前つきはフェーダーを離すたびに保存済みなので Save の仕事が無い。残る用事は「ほかの score も使っている元に触らずに変種を作る」だけ。score を写しへ向けるかは場合によるので、既にあるボタンに任せた。
  - 比べた形: ボタンを消す（変種を作る道がテキストだけ）／Save As…（Default 側は自動命名なので同じボタンが訊いたり訊かなかったりする）／Duplicate が score も向け直す（試聴中の別の mix を写したときに score が黙って変わる）。
- **Use in This Score** で `(Default)` を選んだとき: score の `mix` の項目を丸ごと消す（上書きの行も。残すと名前なしのブロックになる）。
- mix なしのときのフェーダーの書き込み（`set`）はサーバーも断る（`MixEditor.NothingToWriteIn`）＝ページは頼まない。
- 名前は自動（訊かない）。名前の変更はテキストで（mix の名前の改名の道具はまだ無い＝§4.6 の「未」）。

**確かめ**: C# `MixEditorTests`（Save・Duplicate・名前の数え方・mix なしでは書かない）・`MixBlockTests`、TS `previewLiveLevels.test.ts`・`mixOfLevels.test.ts`。実物の VS Code は未（`MANUAL-CHECKS`「mix には名前・Save と Duplicate」）。

### 4.9 テキストの mix がミキサーに付いて来る（オーナー要望 2026-11-28・第1424）

オーナー「lys テキストに `mix {}` を追加したり削除したら、リアルタイムでミキサーウィンドウに反映して。もしプレビュー更新のパフォーマンスに悪影響があるなら、反映はやめて」。それまでミキサーが mix を読み直すのは、開いたとき・自分のボタンで書いたとき・score を替えたときだけだった。

- **サーバーへの問い合わせは増やさない**: 描き直しのたびにヘッダの長さのために頼んでいる書き出し（`requestLength` → `soundingNotes`・`soundingOnly`・テキストが落ち着いてから 1 回）の答えに、もとから `Mix`（score 自身の mix の行・`Own`・ファイルの mix の名前）が乗っている。拡張はそれを取っておき（`soundingCache.mix`）、**前に知らせたものと違うときだけ**ページへ `mixChanged`（`mix`・`mixInfo`）を送る（`mixTold`＝uri・score・`Mix` の JSON）。増えるのは、落ち着くたびに小さな `Mix` を 1 回 `JSON.stringify` することだけ。`soundingParts`（第1289）・`mixerRanks`（§14）と同じ乗り方。
- **ページ**（`case 'mixChanged'`）: `takeMix`・`takeMixInfo`＝一覧（追加・削除・改名・「— this score」の印）と全部のフェーダー・パンがテキストの値になる。行は作り直さない（`mixRefreshers`・`partRefreshers`）。パネルが閉じていても受け取る＝鳴らしている途中にテキストで `volume` を書き換えると音量が付いて来るはず（`settleMix` が `applyLevels` を呼ぶ・耳では未確認）。
- **別の mix を試聴している間**: 答えは score 自身の mix なので、試聴中の mix の行は入っていない。パネルが開いていれば一覧を頼み直す（`requestParts`＝書き出し 1 回。mix のテキストが変わったときだけ）。閉じていれば何もしない（開くときに頼む）。試聴中の mix がテキストから消えていれば、その答えで試聴が解ける（`takeMixInfo`）。
- **読めないテキスト**（書きかけの `mix x {`）は何も知らせない＝ミキサーは前のまま。直れば、変わっていたときだけ知らせる。
- ミキサー自身が書いたとき（フェーダーを離す）も同じ道で知らせが来るが、値はもう同じ。（第1424 の「199% で離すと +6dB に寄る」は §4.14 で無くなった＝目盛りが書く値そのもの。）

**確かめ**: 実物の VS Code（Lab `p1424/vscode-e2e`・Debug のサーバー・拡張がページへ送るメッセージを読む）で、mix を書く・score が名指す・行の値を書く・2 つ目を足す・改名・削除・score の項目を消す・全部消す のそれぞれで `mixChanged` が 1 回、中身がテキストどおり。音符の編集では 0 回。どの編集でも `lengthData` は 1 回のまま・`partsData` は 0 回＝問い合わせは増えていない。書きかけの `mix broken { melody volume` では 0 回。ページのスクリプトエラー 0。網は `previewRanges.test.ts`・毒 5 本赤（Lab `p1424/poisons-ts.ps1`）。画面は誰も見ていない（`MANUAL-CHECKS`）。

### 4.10 フェーダーはドラッグ中もテキストに書く（オーナー要望 2026-11-28・第1424）

オーナー「フェーダーをドラッグしたら、リアルタイムで lys に反映して。lys 上の数字をくるくる動かして」。§4.2 の「離したときに書く」を改めた（音は前からドラッグ中に付いて来ていた）。

- **ページ**: フェーダーとパンの `input` のたびに `mixEdit`（`action: 'set'`・**`live: true`**）を送る（`writeMixLive`）。同じ数字は 2 度送らない（フェーダーの何 % かは同じ 0.1 dB になる）。mix なし（`(Default)`）のときは今までどおり何も書かない。離したとき（`change`）は今までどおり `live` なしの `set`。
- **拡張**（`mixWriteCore.ts`・`queueWriteMix`）: 書き込みは **1 件ずつ順に**（サーバーに編集を訊く → 文書に当てる）。待っているドラッグの段は、同じ数字（同じ mix の同じ行の音量かパン）の後の書き込みが来たら置き換える＝書くのは最新だけ、テキストが手より遅れるのは書き込み 1 件ぶんまで。`live` でない書き込み（離した値・Use in This Score・Save）は決して捨てない。
- **Undo はドラッグ 1 回で 1 回**: 文書を映しているエディタに `TextEditor.edit` で当て、最初の段は `undoStopBefore`、途中の段はどちらも無し、離した値で `undoStopAfter`（`mixUndoStops`・パネルごとの `dragOpen`）。離した値が最後の段と同じで書く物が無いときは、次の書き込みが自分の段を開く（その後の打鍵は VS Code が別の段にする＝実機で確かめた）。
- **エディタが見えていないとき**（プレビューだけ出している）: ドラッグの段は書かない（数字を見る人がいない・`WorkspaceEdit` だと段ごとに Undo が増える）。離した値は今までどおり `WorkspaceEdit` で書く。
- **書けない段は黙る**（テキストが先に進んだ・書きかけ・`using` 先の mix）: `mixEditFailed` は離した値のときだけ言う。段は `mixEdited` も言わない。
- **手が乗っている間は §4.9 の知らせを聞かない**（`mixHeld`）: 書いた 0.1 dB の値でつまみが手の下から動くのを防ぐ。`input` で立ち、離したとき（`change`、取った所で離して `change` が来ないときは `pointerup`・`blur` の後）に倒す。
- **値段**: ドラッグの 1 段ごとに `lilysharp/mixEdit` 1 回と文書の編集 1 回、その編集がプレビューの描き直しを 1 回起こす（mix の数字だけなので絵は同じ）。長さの書き出し（§4.9）は手が止まってから。**ドラッグ中だけ**の値段で、打鍵の値段は変わらない。

**確かめ**（実物の VS Code・Lab `p1424/vscode-e2e/run2.js`・ページの頼みを拡張の受け口へ直に送る）: 40 段を 15 ms おきに送る → ドラッグ中に 40 回テキストが変わり、どれも前の段より先の値（戻らない）、離した値で終わる・`mixEdited` は 1 回・`mixEditFailed` は 0。**Undo 1 回で全部戻り、Redo 1 回で戻る**。1 段と同じ値で離す（キー操作）→ 書くのは 1 回、その後に打鍵 → Undo は打鍵だけ、次の Undo がフェーダー。フェーダーのドラッグの後にパンのドラッグ → Undo 2 回。書けない段は黙り、離した値が理由を言う。ページのスクリプトエラー 0。網は `mixWriteCore.test.ts`・毒 12 本赤（Lab `p1424/poisons2-ts.ps1`）。⚠️ ページのスライダーを実際に手で引いてはいない（`input`・`pointerup` の配線は網の文字列だけ）＝`MANUAL-CHECKS`。

（第1425 の訂正: ここに「`set` にファイルに無い mix の名前を渡すと score 自身の mix へ書くのは直すべき」と書いたのは誤り。**決めてあった動き**＝再生が無い名前を score 自身の mix として聴く（`MixPlanReader.Heard`）ので、書く先も同じにしてある。網は `MixEditorTests.AMixChosenToBeHeard_IsTheOneWritten`。）

### 4.11 mix の volume・pan の上でステップキー（オーナー要望 2026-11-28・第1424）

オーナー「lys のエディタ上で、volume と pan の数字の上で ctrl+shift+up/down で数字を増減できるようにして」。`NoteStepper.Mix.cs`（`Step` の頭で `PaperLengthStep` の次に見る＝mix の語は 1 つのノードの中のトークンなので `TargetAt` には乗らない）。読みは `MixPlanReader.WordsOf`＝再生・検証と同じ 1 つの読み。

- **volume**: Ctrl+Shift+↑↓ で **1 dB**、Ctrl+Shift+PgUp/PgDn で **6 dB**（半分・2 倍。tempo の 1 と 10 と同じく、小さいキーに小さい段）。小数は保つ（`-3.5dB` → `-2.5dB`）。`-60dB`（無音）と `+6dB` で止まる＝大きい段は端の上で止まり、その次はステータスバーが言う。綴りは `SpellVolume`（`0dB`・正は `+`）。
  - **下は `-40dB` で一度止まり、次の一押しで `-60dB`（無音）**（オーナー 2026-11-28「下限の数字が下に行き過ぎる」）。ミキサーのフェーダーの一番下の音のある目盛り＝`-40dB`、その下＝無音（§4.14 の `dbOfPlace`）と同じ段＝`-41`〜`-59` はフェーダーが書かない値なので、ステップキーも通らない（上から 60 回押す道だった）。大きい段も `-40dB` の上で止まる（`-36` → `-40` → 無音）。それより下に書かれた値（`-52dB`）は ↓ で無音・↑ は 1 dB ずつ。無音から ↑ は `-40dB`。`-40dB` に下りたときステータスバーは「(the quietest; next is silent)」。定数は `NoteStepper.MixVolumeQuietest`。文法の範囲（−60〜+6）は変えていない。
- **pan**: 1 と 10。**ミキサーのスライダーと同じ向き**＝↑ は右のスピーカーへ、↓ は左へ、`C` を通る（`2L` → `1L` → `C` → `1R`）。「数字が増える」だと `C` で向きが決まらず折り返すので採らなかった（Claude の判断・LILYSHARP-OWN）。
- **場所**: 値の上（末尾に触れる所も・ダブルクリックの選択も）と、その `volume`／`pan` の語の上。名前つきの mix でも、score の中の上書きの行でも。行の名前の上・語のあいだ・`mix`／名前の上ではこのステップは起きない（今までどおり）。
- **読めない値**（`-3db`・`120R`）と値の無いキーは、何も変えずにステータスバーが書き方を言う。
- 音は鳴らさない（`StepResult` に音高なし）。書き換えは §4.9 の道でミキサーと再生に届く。

**確かめ**: C# `StepRequestTests`（値の形・端・読めない値・score の中・外れた所）・毒 12 本赤（Lab `p1424/poisons-cs.ps1`）。実物の VS Code（Lab `p1424/vscode-e2e/run3.js`）で、キーに結ばれたコマンド（`stepSemitoneUp`／`Down`・`stepUp`／`Down`）を値の上で呼ぶ → テキストとステータスバーがそのとおり・Undo は 1 押しずつ。キーボードは誰も押していない（`MANUAL-CHECKS`）。README と site のキーの表には未記載（release のときに mix の節と一緒に）。

### 4.12 行のオン／オフも mix に書く＝`on`／`off`（オーナー決定 2026-11-28・第1425）

オーナー「mix {} には、各トラックのオンオフ（ミュート）の状態も保存するようにして」「ミュートだけではなく、score {} に書いていないパートを鳴らすことも記録できないといけない」。§4.3 の 1（ミュートは保存しない）を改めた。文法は 3 案（`on`／`off`・`mute`／`play`・`mute on`／`mute off`）から **`on`／`off`**（オーナー）。

```
mix stage {
  melody  volume -3dB  pan 20L
  bass    volume +2dB  off     // 鳴らさない。volume と pan は残る
  harmony on                   // 鳴らす。score に段が無いパートでも
  voice melody  off
}
```

- **意味**: `off`＝その行は鳴らない。`on`＝鳴る（その mix で鳴らすどの score でも。score が鳴らさないパート・score が歌わない声・歌うだけのパートの楽器も）。どちらも書いていない行は score のとおり。値の無い語で、行の設定のあいだのどこにでも書ける。part・コード行・voice の行のもの＝`audio` と `score` は取らない（LYS9202・録音のオンはミキサーのボタンと隣のファイルの "silent" が言う・Claude の判断＝要るなら後で足す）。同じ行に 2 つ書けば最後が効く（警告）。`on`・`off` という名前の part は行にできない（`volume`・`pan` と同じ）。
- **読み**: `MixStrip.On`（`bool?`）・`MixPlanReader`（`MixWordRole.Switch`・`Row.SwitchWord`）。再生の答えの `Mix.Lines[].On`。
- **鳴らす所は 1 つの読み**（`playbackCore.underMixSwitches`）: mix のスイッチを練習メニューのリスト（`muted`・`extraOn`・`instrumentsOn`・`voicesOff`・`voicesOn`）に重ねる。使うのは 3 か所——プレビューのミキサー（下）、書き出し（`exportPlan`・`singJobs`）、`lysc wav`（`exportPlan` 経由）。
- **ミキサー**: mix を聴いている間、行のボタン（名前）の押し込みは **mix の言葉そのもの**（`settleSwitches`＝この score の行を「score のとおり」に戻してから mix のスイッチを重ねる。別の score の行は名前で持っているので触らない）。ボタンを押すと mix に書く（`writeSwitches` → `mixEdit` の `switch` → `MixEditor.Switch`）: score のとおりでない状態は `on`／`off`、score のとおりに戻れば語を消す（その語しか無い行は行ごと消す）。Shift+クリック（この行だけ）や As scored のように何行も変わっても**編集は 1 回＝Undo 1 回**。テキストにあって効果の無い語（score にあるパートの `on`）は、別の行のボタンでは消さない。**ソロ・All・Play（グループ）は保存しない**（`eff()` がリストの上に重ねる）。Reset Listening は名前つきの mix の行のリストに触らない（mix の言葉＝ファイルの言うこと。mix なしで聴いているときだけ score のとおりに戻す）。
- **mix を聴いていない間**（`(Default)`）は今までどおり聴き手のもの。**Save** がフェーダー・パンと一緒に、score のとおりでない行の `on`／`off` を書く（`tempStrips`）。Duplicate は行をそのまま写す。
- **パネルを開いていなくても効く**: スイッチのある mix を聴く score では、ページがその score の行の一覧を 1 回だけ頼む（`settleMixSwitches`＝`requestParts`。スイッチの無い mix では頼まない＝今までどおり）。届くまでの間に Play を押すと、その間だけスイッチ抜きで鳴りうる（届いた時点で鳴らし直す）。
- **書き出しとページの受け渡し**: ページは `practiceState.mixSwitched` で「リストはもう mix どおり」と言う＝書き出しは重ね直さない（ソロで鳴らしている行を mix の `off` が消さないように）。ページが無い書き出しと `lysc wav` は `exportPlan` が重ねる。
- **エディタ**: 補完（行の設定のあとに `off`・`on`、1 行に 1 回、score と audio には出さない）・ホバー・色（キーワード・TextMate の規則も）・**ステップキー**（`on`／`off` の上で Ctrl+Shift+↑ と PgUp は `on`、↓ と PgDn は `off`＝オーナー要望「pgup/pgdn が活用できる箇所には、それも」。**端で止まりローテートしない**＝オーナー要望 2026-11-28「上限と下限をつけて、ローテートしないように」: `on` の上の ↑・`off` の上の ↓ は何も変えず、ステータスバーが「already on／off」。それまでは向きを問わず反対の語に替えていた。上が `on` なのは、鳴る＝フェーダーを上げる側・singer の性別の ↑↓ と同じく 2 つの語の端で止まる形）。

**確かめ**: C# `MixSwitchTests`（読み・断り・再生の答え・`Switch` の書く／消す／行ごと消す／複数行／CRLF／score の中の上書き・Save と Duplicate）・`StepRequestTests`・`MixEditorWordsTests`。TS `mixSwitch.test.ts`（`underMixSwitches`・`exportPlan`・ページの `settleSwitches`／`writeSwitches`／`tempStrips` を本物の関数で）。実物の VS Code（Lab `p1425/vscode-e2e`・14 項目）: スイッチがページに届く・パネルを開かずに一覧を 1 回頼む・ページのリストが mix どおり（bass が muted・extra が extraOn・`mixSwitched`）・`switch` が 4 行を 1 回の編集で書き Undo 1 回で戻る・テキストで `off` → `on` と書き換えるとリストが付いて来る（一覧は頼み直さない）・master は断る・ページのスクリプトエラー 0。

**未**: 耳（鳴る・鳴らない）は誰も聴いていない。ミキサーのボタンを手で押した人はいない（`MANUAL-CHECKS`）。`lysc wav` の声（`--singer`）は mix の `voice … on／off` を見ない（楽器の行は見る）。歌い手の行が 2 本あるパート（`part#2`）は行が 1 つなので、先頭の声の状態が書かれる。README・site は未記載。

### 4.13 Remove Unused Mixes（オーナー要望 2026-11-28）

オーナー「エディタの右クリックメニューに、remove unused mix みたいなメニューを追加して」。ミキサーの New…／Duplicate が残した試しの mix を片付ける道具。検証器は「どの score も指さない mix」を警告しない（§4.1・プレビューで選べる）ので、直しではなく頼まれたときの片付け。

- **場所**: 右クリックの **Clean Up** サブメニュー（`@todo`・`@or`・弦番号の仲間）とコマンドパレット。メニューに出るのは、トップレベルの名前つき mix のうちどの score の `mix NAME` にも無いものがあるときだけ（`menuContextCore.fileMenuContext` の `hasUnusedMixes`＝コメントと文字列を除いた括弧の深さで読む近似。決めるのはサーバー）。
- **使われている**＝どれかの score の mix の項目が名前を書いている（`mix stage`・`mix stage { … }`。後の項目に上書きされた項目も＝score に書いたものは残す）。同じ名前の宣言が 2 つあれば最初が使われる方（参照は最初に結ぶ）＝2 つ目（LYS エラー）は消す。
- **木**: 再生と同じ `using` を読んだ木（文書はその先頭）。score が `using` 先の mix を名指すのは数えるが、`using` 先の mix は消さない。**score が 1 つも無いファイルは断る**（ほかのファイルが `using` で読んでその mix を名指しているかもしれない＝見えない）。閉じていないブロックは触らない。
- **消える範囲**（Claude の判断）: ブロックが行を独り占めしていればその行ごと・閉じ括弧の行のコメント・すぐ上の `//` コメント行（その mix の説明）・前後が空行なら空行 1 つ（空行が二重に残らない）。行を分け合うブロックは自分と隣の空白だけ。
- 全文の置き換え 1 回＝Undo 1 回で戻る。何を消したかを通知が名前で言う。消すものが無ければそう言う。
- Core `Editing.UnusedMixRemover`・要求 `lilysharp/removeUnusedMixes`・コマンド `lilysharp.removeUnusedMixes`。

**確かめ**: C# `UnusedMixRemoverTests`（6 本: コメントごと・連続と端の空行・CRLF・上書きと重複名・断りと閉じていないブロック・行を分け合う・`using` を読んだ木）。TS `menuContextCore.test.ts`（出し分けの近似）・`previewCore.test.ts`（全文置き換えの 1 つの門）。**未**: 実物の VS Code でメニューを開いた人はいない（`MANUAL-CHECKS`）。README・site は未記載。

### 4.14 フェーダーの目盛りは dB（オーナー要望 2026-11-28）

> ⚠️ **2026-11-30 に変わった＝§4.16**: 目盛りは一様でなく卓の法則（0dB が 82%）、位置は 0〜1000。Listen 側のフェーダー（Score のグループ・録音のパート）も dB。下の「位置 41＝0dB」「max="47"」は古い。

経緯: テキストの `-39dB` がミキサーで `-40dB` と出た（オーナー報告）。原因はフェーダーの位置が gain の 0〜200 % の整数で、下の方では 1 % に何 dB も入ること（1 % が −40dB、2 % が −34dB）。まず数字だけをテキストの gain から読むようにし（`dbOfGain`）、続けてオーナー「フェーダーの目盛りも dB で刻むようにして」。

- **刻み**: **1 目盛り＝1 dB**（ステップキーの 1 押しと同じ・`NoteStepper.MixVolumeSmallStep`）。位置 0＝無音（`-60dB`）、1＝`-40dB`（`MixVolumeQuietest`＝ステップキーの下限と同じ）、…、41＝`0dB`、47＝`+6dB`（`FADER_TOP`）。0dB が上から 6 目盛り目＝卓のフェーダーの「ユニティが上の方」の形。`dbOfPlace`／`placeOfDb`（`previewHtml.ts`）。
- **なぜ 1 dB で一様か**（Claude の判断）: ステップキーと同じ格子にすると、テキストで押した値とフェーダーで引いた値が同じ目盛りに乗る。テキストに書かれる値も整数 dB になる（% の頃は `-2.9dB` のような値が書かれた）。卓の多くは −20dB より下を詰めるが、−40〜−20dB に行程の 45 % を使っても、伴奏を下げる用途には使える範囲（−20dB は 10 %）。細かくしたいときはテキストに小数で書ける（`-3.5dB`＝つまみは隣の目盛り、数字は `-3.5dB`）。
- テキストの値が目盛りのあいだ（小数）や −40dB より下（`-52dB`）なら、つまみは近い目盛り（音のある一番下は 1）に立ち、数字はテキストの値（`shownDb`）。つまみを動かした時から目盛りの値になる。
- ダブルクリックは `0dB`（位置 41）。矢印キーは 1 dB。録音の行のフェーダー（ページの HTML の `audioLevelSlider`）も同じ目盛り（`max="47" value="41"`）。
- **変えていないもの**: Listen 側のフェーダー（Score のグループの `scoreLevel`・録音のパートの行）は聴く人の音量で、mix ではない＝今までどおり 0〜200 %。

**確かめ**: TS `previewLiveLevels.test.ts`（全目盛りの往復・目盛りのあいだと下限より下・HTML の目盛り・`refresh` と入力の形）・`mixWriteCore.test.ts`・`mixSwitch.test.ts`。**未**: 実物のミキサーで引いた人はいない（`MANUAL-CHECKS`）。

### 4.15 ステップキーを押しっぱなしでもフェーダーが付いて来る（オーナー要望 2026-11-28）

オーナー「mix { volume } の上で ctrl+shift+up/dn を押したままにしたとき、エディタでは連続的に数字が変化するけど、フェーダーは連動して動かない。キーを離したタイミングでフェーダーの位置がジャンプする」「楽譜レンダの速度に悪影響がない形で」。原因: テキストの mix がミキサーに届くのは §4.9 の道＝テキストが落ち着いてからの長さの書き出しに乗った `mixChanged` だけだった（押している間はテキストが落ち着かない）。

- **速い道**: ステップキーが mix の行の値（`volume`・`pan`・`on`／`off`）を変えたら、`StepResult.Mix`（`StepResponse.Mix`）が立つ。拡張は編集を当てた直後にプレビューへ `mixStepped`。ページは**聞こえている mix だけ**を `lilysharp/mixHeard`（`requestMixHeard` → 答え `mixHeard`）で頼み、`takeMix`／`takeMixInfo` でフェーダー・パン・音（`applyLevels`）を合わせる。手がつまみに乗っている間（`mixHeld`）は取らない。mix なし（`(Default)`）では頼まない。試聴中の mix もその名で頼むので、そのまま合う。
- **値段**: `lilysharp/mixHeard` は `ScorePlayback.MixOf`＝再生の答えの `Mix` と同じもの（網で JSON が一致）を、書き出しなしで作る＝描き直しと同じ展開済みの木（`ExpandUsings(doc)` は同じテキストに同じ木を返す）を歩くだけで、自分では解析しない。描き直しの道（`requestLength` の書き出し・`partsData`）には何も足していない。
- **頼みは同時に 1 本**（`askMixHeard`・`mixAsking`／`mixAskAgain`）: 答えを待つ間に来た段は、答えの後に 1 回だけ頼み直す＝押しっぱなしの繰り返しはサーバーが答える速さでしか頼まず、溜まらない。
- 落ち着いた後の §4.9 の `mixChanged` は、速い道が知らせた score 自身の mix と同じなら送らない（拡張の `mixTold` を速い道でも書く）。
- 手で数字を打ったときは今までどおり §4.9（落ち着いてから）。速い道はステップキーだけ。

**確かめ**: C# `StepRequestTests`（mix のステップは `Mix`・端で止まったときは立たない・`GetMixHeard` が score 自身の mix／試聴の mix／score の上書きを再生の答えと同じ JSON で返す）。TS `previewLiveLevels.test.ts`（`askMixHeard` の 1 本まで・mix なしで頼まない・ページと拡張の配線）。**実物の VS Code**（Lab `sessions/p1426/vscode-e2e`・Debug のサーバー）: `-3dB` の上でコマンドを 30 ms おきに 12 回 → テキストは `+6dB`、押している間にページへ `mixHeard` が 9 回（−2 … +6dB・前に戻らない・最後は +6dB）、`mixStepped` 9・`requestMixHeard` 9（同時に 1 本）、`partsData` 0・`lengthData` 1（落ち着いてから）・その `mixChanged` 0、プレビューの描き直し 2 回、ページのスクリプトエラー 0。**未**: フェーダーのつまみが動くのを目で見た人はいない（ページの DOM は読んでいない＝`MANUAL-CHECKS`）。

### 4.16 DAW の見た目・卓の目盛り・Listen 側のパン（オーナー要望 2026-11-30）

オーナー「Cubase などと並べて使うと画面が貧弱に見える。つまみやボタン、フェーダーを画像で飾って」から、同じ日の続きの要望まで。

- **見た目**（`previewDeck.ts`）: ヘッダとミキサーのパネルを、どちらの配色でも暗い DAW の卓にした（ヘアラインの金属・面のあるキー・押すと沈んで LED の色＝再生中の ▶ は緑・⏸ は琥珀・トグルは青・小節と時間は液晶）。絵は SVG の data: URL（CSP に `img-src data:`）。ヘッダのキーの大きさは変えていない＝折り返しは前のまま。パネルのボタンはホバーで字の色を変えない（白い字が「オン」に見えた・オーナー報告）。
- **パネルの上の余白**（同日・オーナー要望）: × は高さを取らない浮動（`margin: 8px -6px -28px 8px`）にし、TEMPO の行とともに 8px 下げた＝Metronome の上端と × の上端がそろう。上の余白は 15px＝下の余白と同じ（実測: 前は上 27px・下 15px）。TEMPO の行と MIX の Save の欄は右に 20px を × に空ける（Metronome の右端はパンの値の右端より 20px 左になった）。
- **練習テンポはヘッダの液晶に**（同日・オーナー決定）: ミキサーのボタン（今はフェーダーの絵）に付けていたテンポの % は外し、液晶の小節と時間の右に琥珀色で出す（`#tempoTag`・`showTempoTag`）。100% のときは出ない。テンポのフェーダーをドラッグしている間も一歩ごとに追う（テンポそのものは今までどおり離したときに決まる）。液晶がその分広くなる＝狭いプレビューでは前より早くヘッダが折り返す。
- **フェーダーのつまみ**（同日・オーナー「線が動く方向に入っているのは不自然」→ 縦の溝と墨の線のアルミ「こういう形は見たことがない」→ 5 案の絵（卓の黒・アルミの平ら＋赤線・細い筋の黒・丸い黒＋青く光る線・平らな灰色）を見せて **A＝卓の黒いつまみ** に決定）: 黒いゴムの帽子・上からの光・上面のくぼみ・動く方向と直角の白い指標線 1 本。
- **パンはつまみ**: 入力は range のまま（つまみの中で透明に重ねる＝キー・フォーカス・ダブルクリックで C・input/change は前のまま）。上下か左右のドラッグで回す（Shift で細かく）。中央から今の位置まで弧が光る。
- **フェーダーの法則**（§4.14 の「1 目盛り＝1 dB で一様」を改めた）: 「dB の目盛りが等間隔に並んでいるのは違和感がある」。卓の法則 `FADER_LAW`＝位置 0 が無音、4% が −40dB、16% が −30、26% が −24、37% が −18、50% が −12、65% が −6、**82% が 0dB**、100% が +6dB、点のあいだは dB で一様。位置は 0〜1000（`FADER_TOP`）で、読むのは近い整数 dB＝テキストに書く値は前どおり整数 dB。矢印キーは 1 押し 1 dB・PageUp/Down は 6 dB（`stepFaderByDb`）。目盛りの刻みと数字は同じ表から描く（-inf・−30・−24・−18・−12・−6・0・+6、−40 と ±3 は刻みだけ・狭いと −24・−18 の数字を落とす。左端は最初 ∞ だったが小さくて読めず `-inf` に。`-inf` は溝の左端より 3px 左＝目盛りの絵は溝の中しか描けないので、dB のフェーダーの入力を左へ 4px 広げて同じだけ margin で戻し、その入力の背景に描く。これで −30 の数字も入った。`+6` も同じく溝の右端より 3px 右＝入力を右へも 4px 広げて margin で戻し、その背景に描く）。ページの表と `previewDeck.ts` の表が同じことは `previewLiveLevels.test.ts` が見る。
- **dB にした Listen 側のフェーダー**: 録音のパートの行と Score のグループのフェーダー（§4.14 の「変えていないもの」は終わり）。持つ値は前どおり gain（0dB＝1・+6dB≒200%）＝前に動かした値はそのまま dB で読める。テンポは % のまま（上限は 150% → 200%・同日のオーナー要望・刻み 25% ごと・数字は 50・100・150・200）。
- **Score のグループのパン**（⚠️ 2026-12-01 から mix の `score` の行＝§4.19）: score の音（楽器と歌声）をまとめて置く。ページの音の道に **score の母線**（`masterBus.ts` の `scoreBus`）を足し、シンセ・歌声・オシレーターはそこを通ってマスターへ、録音は通らない。母線は 2 チャンネルを `panGains` で掛ける＝バランス（各行の位置は保ったまま寄る）。書き出しは楽器と歌声を描いた後・録音を混ぜる前に同じ掛け算（今は `score` の行の音量も＝`setFile`）。MIDI 出力と DAW の再生では効かない（チャンネルごとのパンしか無い）。
- **録音のパートのパン**（`audioPartPans`・今は Listen 側）: パートは 1 本ずつモノラル（`decodeParts`）＝本当のパン。再生も書き出し（`AudioPlayer.render`）もパートごとに `panStage`。中央でなければ、フェーダーが 0dB でないときと同じく録音の代わりにパートを鳴らす（`usesParts`）。→ 保存は §4.17 の案。
- **Score のグループのフェーダーを保存しない理由**（⚠️ 2026-12-01 にオーナーが改めた＝§4.19。以下はその前の考え。§7 の 5 の控え・オーナーも同意 2026-11-30）: mix には各パートの音量がすでに書かれている＝グループの音量も書くと同じ音量に書き方が 2 つできる。グループのフェーダーとパンは「録音を聴くために楽譜を一時的に下げる・寄せる」その場の道具。
- **部品をそろえる**（同じ日の続き・オーナー「同じ物理スイッチの部品で組み立てられたような印象に」）: フェーダーはどれも 148px（テンポも）・同じ絵。各行の右に「フェーダー 148・数字 34（動かしている間も出る・無音は `-inf`＝`-∞` は小さくて読めなかった）・つまみ 28・パンの値 29」の列（252px。数字を 28px に詰めたらつまみが近すぎた＝戻した）を置き、MIX の行もその列を取る（`.mcol`）＝Save／Duplicate の左端は下のフェーダーの左端。**落ち着いた形（同日の最後）**: TEMPO と MASTER の名前は左の列（グループ名と同じ）、フェーダーはそのすぐ右（Play と同じ x・二つのフェーダーがそろう）、TEMPO の行はフェーダーと % の右に Count-in・Metronome（絵のキー）。余白の整え（同日の最後）: Count-in・Metronome は行の右端へ（Metronome の右端＝下の行のパンの値の右端）、MIX の一覧はその手前まで伸び、Save／Duplicate は 2 つのキーの 80px の欄の頭＝Count-in の左端。フェーダーの横の dB と % は左寄せでフェーダーの側に（5px あけ、つまみまでは残りの幅）＝「つまみの数字に見える」を直した。つまみはフェーダーの右からパネルの縁までの真ん中（実測でフェーダーの端 724・縁 858 → 中央 791 に合わせ、行の中の位置から 10px 右に描く＝`.knob { left: 10px }`、数字とパンの値は動かさない）。MASTER のつまみもフェーダーとの間隔はほかの行と同じ。以下は途中で試した形の控え: TEMPO の行は左から Count-in・Metronome（字でなく絵のキー＝メトロノームはヘッダのミキサーのボタンが昔着ていた絵・`0cad1415e`、Count-in は拍の点が再生の三角へ続く絵。名前は `aria-label` とツールチップ）。2 つのキーは下の行のボタン（Play）と同じ x から）、名前 TEMPO はフェーダーのすぐ左（MASTER も同じくフェーダーのすぐ左・右端が TEMPO とそろう。数字と TEMPO を溝の線の高さに上げる案は試して戻した＝パンの値と高さがずれて見える。行の中央のまま（卓のフェーダーの銘板のように）、その後に列のフェーダー（オーナー指定・いくつかの並びを試した末。左のグループ名の列から TEMPO だけ外れる）。
- **並び**: Score と Recording の見出しは列をそろえる（Play と録音の名前は同じ幅・All・フェーダー・数字・つまみ。パートの無い録音の All は見えないまま場所を取る）。録音のパートは名前が決まった 6 つ（vocal・guitar・piano・other・bass・drums）＝名前のボタンは固定幅、行の余りは名前の前に置き、フェーダーから右は見出しの列の下。

**確かめ**: TS `previewLiveLevels.test.ts`（法則の値・整数 dB の往復・目盛りとページの一致・Score の母線へのパン・Score のフェーダーの配線）・`scoreBus.test.ts`（1 つの文脈に 1 つ・マスターへ・`panGains` の掛け算・シンセと歌声は通り録音は通らない）。ヘッドレスのブラウザでページを撮って見た目を確認（Lab には置いていない）。**未**: 実物の VS Code で見た・聴いた人はいない（`MANUAL-CHECKS`「DAW の見た目と卓の目盛り」）。

### 4.17 録音のパートも mix に書く（案・オーナーが方針に同意 2026-11-30・未着手）

オーナー「レコーディングのフェーダーを保存してもいいような気がする」→ Claude は一度「録音ごとに覚える（mix と無関係）」を推したが、録音の見出しの行はすでに mix の `recording` の行なので、パートも mix に書くほうがそろう、に改めた（名前つきの mix で「歌の練習では vocal を下げる」が持てる）。

**文法（案）**: 録音の行の `audio`（§4.18 で `recording` から改めた）の次に、決まった 6 つの名前のどれかを書くとそのパートの行。

```
mix practice {
  audio            volume -6dB  pan 20R     // 録音の全体（今のまま）
  audio vocal      volume -12dB pan 30L
  audio drums      off
}
```

- 名前は 6 つに決まっている＝**録音が隣に無くても綴りは検査できる**（`audio vox` はエラーで、6 つを並べる）。score に `vocal` という part があっても `vocal volume …` はその part、`audio vocal …` は録音のパートで、ぶつからない。
- 設定は `volume`・`pan` と、パートの行だけ `on`／`off`（score の行と同じ・§4.12。録音の全体は今どおり取らない）。ソロ・All は保存しない。
- ミキサーのパートの行のフェーダー・パン・名前のボタンは、score の行と同じく聞こえている mix を書く（`(Default)` の間はページの一時の値＝`tempMix`、Save で書く）。Reset Listening は名前つきの mix には触らない。

**隣に録音が無いとき**（オーナーの指摘・同意済み）:

| 状態 | 動き |
|---|---|
| `<stem>.orecchiante.json` が無い | パートの行は効かずに残る。エラー・警告にしない（ファイルを人に渡せば普通に起きる）。ホバーで「隣に録音が無い＝まだ効いていない」 |
| 録音はあるが `parts` が無い（分離していない） | 録音を丸ごと鳴らし、行は残る。ミキサーにパートの行は出ない＝テキストでだけ見える。ホバーで言う |
| 一部のパートだけある・読めない | あるパートにだけ効く。残りの行はそのまま |
| 画面から書く | パートの行が出ているとき（パートがあるとき）だけ |
| `lysc` の書き出し | 録音を混ぜない＝パートの行も読み飛ばす（§4.7 のまま） |

**作る前に確かめること**: ホバーのために言語サーバーが隣の `<stem>.orecchiante.json` とその `parts`（`{ name, file }`）を見るか、拡張が言うか（今は `recording` の補完も隣を見ていない＝§4.6）。Core の読み取り（`MixPlanReader`）・検証・書き戻し（`MixEditor.Set`）・再生の答えの `Mix.Lines` に録音のパートの `Kind`・補完と色・`GRAMMAR.md` §2.7。

### 4.18 録音のグループは AUDIO・mix の行は `audio`（オーナー決定 2026-11-30）

ミキサーのグループ名 RECORDING が長く、名前の欄が他の行の余白を広げていた。オーナー案は REC、Claude は AUDIO を推した（REC は DAW では録音待機の赤いボタン＝Lily# は録音しない。Cubase は音声ファイルを鳴らすトラックをオーディオトラックと呼ぶ・5 文字で SCORE・TEMPO とそろう）→ AUDIO に決定。続けてオーナー「mix のテキストに書く語も audio に変えちゃう方が良いのでは」＝画面とテキストの名前をそろえる。

- **行の語は `audio`**（`MixPlanReader.AudioWord`）。`recording` は**読まない**（移行も別名も無し＝ユーザーはまだ少なく後方互換はコストと考えない、の方針どおり。書けば「その名前の part は無い」LYS9201）。補完・ホバー（`**Line** \`audio\``）・色（tmLanguage）・LYS9201 の文・`GRAMMAR.md` §2.7・`GRAMMAR_FOR_LLM`・`SYNTAX_REFERENCE`・site・両 CHANGELOG を替えた。`audio` という名前の part は行にできない（`part audio` と書く・`recording` だった頃と同じ）。
- **変えていないもの**（当時）: 線の種類と、ページ・拡張・サーバーのあいだで線を言う語＝内側の約束。→ **2026-12-04（オーナー決定「内部の識別子も直してしまいたい」）に `audio` にそろえた**: `MixLineKind.Audio`・`MixLine.Audio`・`mixEdit` の `kind: 'audio'`・`MixPlanReader.LineOf("audio", …)`・`Mix.Lines` の Kind `audio`。録音そのもの（隣のファイル・`audio.ts`）も同じ（`audio-design.md` 冒頭）。CHANGELOG の「the recording」は英文としてそのまま。
- 名前の欄は一番長い MASTER に合わせた（8.4em → 6.6em）。ミキサーの幅は 550px → 532px。

**確かめ**: C# `MixEditorWordsTests`・`MixBlockTests`・`MixEditorTests`・`MixSwitchTests`・`StepRequestTests`（綴りを `audio` に）＝Mix と StepRequest の 574 本が緑。TS `previewRanges.test.ts`・`previewLiveLevels.test.ts`（グループ名とラベル）。

### 4.19 Score のフェーダーとパンは mix の `score` の行・Master は聴き手のもの（オーナー決定 2026-12-01）

ミキサーの SCORE のグループのフェーダー（`scoreLevelSlider`）とパンのつまみは聴き手のもの（保存しない）で、MASTER の行は mix の `master` の行を書いていた。オーナーの決定でこれを入れ替えた: score の音をまとめて下げる・寄せるのは曲の一部として書き、マスターは聴く人の音量。

- **行の語は `score`**（`MixPlanReader.ScoreWord`・線の種類 `MixLineKind.Score`・`Mix.Lines` の Kind も `score`）。`score volume -3dB pan 10L`＝score の音（楽器と歌声＝録音でないもの全部）をまとめて、各行の上に掛ける。`on`／`off` は取らない（`audio` と同じ＝行ごとに付ける）。`score` は予約語なので、その名前の part は無く行とぶつからない。score の中の上書き（`score { mix m { score volume -6dB } … }`）でも同じ（パーサーは mix のブロックを語のまま持つ）。
- **`master` の行は無い**: 読まない・補完に出ない・色も付けない。書けば part の名前として読まれ、その名前の part が無いという LYS9201（特別な文は出さない）。
- **プレビュー**: SCORE のフェーダーとつまみは `mixControls('score', …)`＝AUDIO の行と同じ道（動かしている間は `rawMix` に先に入れて鳴らし、離すと `lilysharp/mixEdit` の `kind: 'score'`）。mix の切り替え・試聴・テキストの書き換えに付いて来る。`(Default)` の間は `tempMix.score`＝Save が書き、Reset Listening が消す（行のフェーダーと同じ）。音は **score の母線**（`scoreBus`＝音量とパン）に掛ける＝シンセ・歌声・オシレーターは通り、録音は通らない。MIDI 出力と DAW の再生では効かない（前の Score のパンと同じ）。
- **MASTER**: 聴き手のもの（`masterLevel`・`masterPan`）＝テンポ・メトロノームと同じく保存しない。ページのマスターの母線（`masterBus`）に掛け、Reset Listening で 0dB・C に戻す。書き出しには掛けない。
- **書き出し**: 楽器と歌声を描いた後・録音を混ぜる前に `score` の行の音量とパン（`audioRender.ts` の `setFile`）。行はサーバーの `Mix`（mix なしのときはページの `mixNow`）から読む＝プレビューの書き出し・動画・`lysc wav` で同じ。ファイル全体は `fileLevel` で揃えるので、`score volume` が効くのは録音との釣り合い。`lysc wav` の歌声は `score volume -60dB` なら歌わせない。

**確かめ**: C# `MixBlockTests`（`score` の行の読み・score の中の上書き・`master` は知らない part）・`MixEditorTests`（`score` の行を書く・書き換える・要求の `kind: "score"`）・`MixSwitchTests`・`MixEditorWordsTests`（補完に `score`・ホバー・色・TextMate の語）・`StepRequestTests`・`ExportRequestTests`。TS `previewLiveLevels.test.ts`（Score の母線に `score` の行・マスターに聴き手の値・`setMixLive`／`writeMix`／`tempStrips` の `score`・配線）・`scoreBus.test.ts`（母線の音量とパン・書き出しで録音の前）・`previewRanges.test.ts`（Reset Listening）・`mixOfLevels.test.ts`・`playbackCore.test.ts`。**未**: 実物の VS Code で聴いた人はいない（`MANUAL-CHECKS`）。

## 5. プラグイン（VST3・CLAP）

**段 A: オフライン＝歌声と同じ道。**

- 小さなネイティブのホスト（別プロセス・`lilysharp-host`）が、パートの MIDI をプラグインに通して WAV に描く。
  プレビューと書き出しは、それを歌声と同じく楽器の代わりに混ぜる（`VoiceTrack` と同じ扱い・キャッシュはステムと同じ鍵の考え方）。
- プラグインの画面はホストが自分の窓で開く（拡張も言語サーバーも窓を持てない）。設定はプラグインの状態を隣のファイルに保存する。
- 言語: `part lead { plugin "Vital" }` のような 1 行（文法は未決）。プラグインが無い機械ではサウンドフォントで鳴り、そう言う。
- 編集のたびに描き直す＝待ちがある（歌声と同じ `waiting`）。試し弾き（キャレットの音）はサウンドフォントのまま。

**段 B: リアルタイム。**

- ホストが音声デバイスを持ち、§3 のグラフをそのまま鳴らす。つまみを回しながら聴ける。録音（マイク・ライン）もここ。
- 頁は MIDI 出力と同じく壁時計で光らせる（`followAlong` は時計の関数を取る＝もうある形）。
- このとき mixCore をどうするか（ホストの中で JS を回すか、ネイティブに書き直すか）は段 B の設計で決める。

**未確認（作る前に確かめる）**

- VST3 SDK のライセンス（最近変わったという記憶だけ）と GPLv3 との相性。CLAP は MIT。
- ホストを書く言語（C#＋P/Invoke で CLAP の C ABI は呼べる。VST3 は C++ の境界）。配布は OS ごとのバイナリになる
  ＝MIDI 出力のとき「自前のネイティブのバイナリは持たない」とした方針（`playback-design.md` §6）を変えることになる。
- プラグインの画面を別プロセスの窓で出したときの使い心地。

## 6. 段取り

| 段 | 中身 | 見える変化 |
|---|---|---|
| 1 ✅ | mixCore（ストリップのゲインとパン・マスター）と網。書き出しを `processSplit`＋mixCore に替える（第1413） | なし。本物のシンセと音色で前後を比べた（Lab `p1413/null/null.mjs`）: 差は −124.1 dB、16 bit のファイルでは標本の 0.1% が 1 だけ違う |
| 2 ✅ | パートごとの線（チャンネル）と、フェーダー＝線の gain（第1414）。自前の Worklet は要らなかった（シンセにチャンネルの gain がある）＝インサートを入れる段 3 で要る | フェーダーが本物の音量になる（プレビューと書き出し）。パンは `mix` と一緒に段 3 |
| 3 | `mix { }` と書き戻し。インサート（EQ・コンプ）とセンドのリバーブ | ミックスが保存される |
| 4 | プラグインの段 A（ホスト・`plugin`・画面・保存） | 手持ちの音源で鳴る |
| 5 | `pianoRoll { }` の表示と動画、DAWproject の書き出し、MIDI 入力 | 別の設計 |
| 6 | プラグインの段 B（リアルタイム・録音） | 別の設計 |

- 段 1 は音を変えないリファクタ＝訊かずに着手できる形。段 2 から先は聴いて決めるものがある。
- **段 3 の内訳**（上から順に）:
  1. ✅ 文法・読み取り・検証（Core）と再生の答えの `Mix`（第1415）。
  2. ✅ エディタが `Mix` を鳴らす（第1416・形は §4.4）: 線の gain と pan をプレビューと書き出しに。歌声・録音・`master` も。
     ⚠️ 3 を入れるまで、フェーダーは 100% のまま下で mix が掛かる＝画面が音を言わない。
  3. 画面（§4.2）: Mix／Listen の見出し・選択欄・試聴と Use in This Score・フェーダーとパンの書き戻し（mix が無ければ名前なしの `mix { }` を作る）。フェーダーの表示は dB。
     - ✅ **サーバーの半分（第1417）＝書き戻しの編集を作る要求 `lilysharp/mixEdit`**（Core `Editing.MixEditor.Set`・網 `MixEditorTests`）。頼み: `renderName`・`mixName`（試聴中ならその mix）・線（`kind`＝part／chords／voice／recording／master と `track`＝答えの `Parts` の名前、歌声は歌うパート）・`volume`（dB）・`pan`（−1〜1）＝書かないものは null。答え: 文書の offset の編集の列（`Version` つき）か `Error`。規則（Claude が決めた・違えば直す）:
       - どのブロックか: 試聴中の名前つき mix → それ。score の中の項目が**自分で書いている**設定はその上書きの行。それ以外は項目が指す名前つきの mix、名前なしの項目ならファイルの既定（既定が無ければ項目自身のブロック）。mix が 1 つも無ければ名前なしの `mix { }` を最初の `score` の上に作る（score が無ければ末尾）。
       - ブロックのどこか: その線でその設定を書いている**最後の**行（効いている行）の値を置き換える。行はあるが設定が無ければ行の最後の語の後ろへ。行が無ければ `}` の前に 1 行（複数行のブロックでは上の行の字下げで自分の行に、1 行のブロックでは `}` の前に空白 2 つあけて）。
       - 値の綴りは `SpellVolume`／`SpellPan`（小数 1 桁・`C`）。読めなかった値（`volume loud`）は置き換え、値の無いキーには値を足す。閉じていないブロックと、`using` で読んだファイルにある mix は断る（文を返す）。改行はファイルのもの。
     - 残り（ページと拡張・未着手）: ページが持つ mix は `previewHtml.ts` の `rawMix`（`takeMix`）で、音は `partLevel`／`voiceLevel`／`audioHeard`／`tellMix` の 4 か所を通る＝フェーダーが mix を書くようになったら、フェーダーの値（`practice.levels`）と mix の gain の掛け算を「mix だけ」に替える所もここ。拡張はページの頼みを `lilysharp/mixEdit` に渡して `WorkspaceEdit` を当てる（型は `editCommands.ts` の `spreadRepeatSigns`。`Version` が今の文書と違えば当てない）。`Mix.Names`・`Mix.Own`・`Mix.Name` は拡張が受け取って捨てている（`extension.ts` の `mixLevels(pb.Mix)`）＝選択欄にはこれをページへ渡す。試聴は頼みに `mixName`（`requestPlayback` と書き出しの 2 つ。書き出しは `ExportParams` にまだ無い）。**Use in This Score**（score に `mix NAME` を書く編集）はまだ無い。
     - ✅ **ページと拡張（第1418）＝§4.5**。上の「残り」は選択欄の使用数の表示を除いて済み。`lilysharp/mixEdit` には `action`（`set`／`use`／`new`）が付いた。
  4. ✅ エディタの言葉（第1419・形は §4.6）: 補完（`mix` の中の行・設定・値、score の中の `mix NAME`）・色・ホバー。SYNTAX_REFERENCE・GRAMMAR_FOR_LLM・両 CHANGELOG・site（`manual-body.html` の Mix の節・`editor-body.html` のパネルの表）もここで書いた。
  5. ✅ CLI の `--mix NAME` と、`lysc wav` をエディタの音にする（第1421・オーナー決定 2026-11-28・形は §4.7）。
  6. インサート（EQ・コンプ）とセンドのリバーブ（`reverb`）。自前の Worklet が要る（§2）。**設計は §8（第1422・案）**＝文法と既定の音はオーナーに訊く（§7 の 10〜13）。
- `lysc wav` は Node の描画を呼ぶ（第1421・§4.7）。MeltySynth は Node が無いときの代わりに残る。

## 7. オーナーに訊くこと

1. （済み: 段 1 はオーナーの「続けて」で着手・第1413）
2. （済み: 第1414 で替えた。オーナーの「続けて」を受けて Claude の推す既定で進めた＝違えば戻す。`practiceNotes` に `lines` を渡さなければ元のベロシティ）
3. `mix` の文法と画面は §4 の案でよいか（§4.3 の 3 つ）。
4. プラグインの形式: CLAP と VST3 の両方か、どちらが先か（段 4 の前でよい）。

**画面（段 3 の 3）の 4 点＝オーナー決定 2026-11-28（第1418・どれも Claude の推しのとおり）**

5. **Score のグループのフェーダー**は保存しない Listen 側に残す（今のまま・mix の上に掛かる倍率）。⚠️ 2026-12-01 にオーナーが改めた＝§4.19（mix の `score` の行）。
6. **Reset All** は Listen 側（テンポ・メトロノーム・ソロ・ミュート・グループのフェーダー）だけを戻し、mix には触らない。フェーダーのダブルクリックはその行を `0dB` と書く。⚠️ 2026-12-01 にオーナーが改めた＝**Reset Listening**: 聞こえているものをファイルの言うことに戻す（ソロ・Master・録音・試聴中の mix・(Default) の保存していない動き。テンポ・メトロノームは自分のパネル）。ミキサーのキーは同じ一覧が違うあいだだけ光る（`transport-mixer-design.md` §18）。
7. **パン**は各行のフェーダーの右の短いスライダー（ダブルクリックで `C`・値は `20L` の形）。
8. **フェーダーの目盛り**: ~~動きは今のまま（0〜200% の直線）で、表示は dB~~ → **2026-11-28 オーナー要望で dB の刻みに変えた（§4.14）**。歌声のフェーダーも同じ幅。
9. **オーナーの指摘（同日）「`mix <name> { }` と名前をつけて複数定義できる文法が活かされていない」**＝選ぶ側（選択欄・試聴・Use in This Score）を同じ便で入れ、画面から名前つきの mix を増やす **New…** を足した（§4.5）。

**インサートとリバーブ（段 3 の 6）の 4 点＝第1422・§8 の案。答えを待たずに §8.6 の 6a・6b は進める**

10. **リバーブの文法**: 行に `reverb 30`（0〜100）、室は `room time 1.8s` の 1 行（§8.4）。これでよいか。
11. **トーン**: 3 バンド（`low -2dB`・`mid`・`high +3dB`）を推す。パラメトリック（`eq 250Hz -3dB`）が先に要るか。
12. **コンプ**: つまみ 1 つ（`comp 40`）を推す。しきい値と比を書く形（`comp -18dB 4:1`）が要るか。
13. **既定の音**（§8.5・Lab `sessions/p1422/reverb/ear/` の 16 本を聴いて）: 書いていない行にも自前の室を掛ける（案 A・推し）か、既定は乾いた音（案 B）か、書いたときだけ（案 C）か。案 A なら量と秒（仮に `reverb 30`・`1.2s`）と、ベースとドラムを半分にするか。

## 8. インサートとセンドのリバーブ（段 3 の 6・案・第1422）

実装の前の設計。測ったものは Lab `sessions/p1422/reverb/`。文法（§8.4）と既定の音（§8.5）はオーナーに訊く＝§7 の 10〜13。

### 8.1 測った事実

**シンセの内蔵リバーブ**（`reverb.mjs`・spessasynth_core 4.3.22・和音 1.5 秒を 4 秒描き、effects の線を乾いた線と比べた）

| 楽器 | MS Basic.sf3 | OS の GM バンク（gm.dls） |
|---|---|---|
| ピアノ・エレピ・ギター・サックス | −23.3〜−25.6 dB | 無音 |
| オルガン・矩形波のリード | −18.7・−17.8 dB | 無音 |
| ヴァイオリン・ストリングス・合唱・トランペット・フルート | −20.8〜−23.0 dB | 無音 |
| ベース | −38.8 dB | 無音 |
| ドラム | −33.3 dB | 無音 |

- **Windows の既定の音（OS の GM バンク）にはリバーブが 1 つも無い。** sf3 ではフォントが楽器ごとに量を決めている。歌声と録音にはどちらでも掛からない。
- コントローラ 91 はフォントの量に足される（ピアノ: 0 で −23.9 dB・40 で −11.6 dB・127 で −3.9 dB。gm.dls でも 40 で −14.9 dB）。
- `reverbGain` を 0 にすると effects の線は無音になり、乾いた線は変わらない（0.0 dB）。`chorusGain` を 0 にしても effects の線は変わらない＝あの線の中身はリバーブだけ。
- 内蔵リバーブの入力はモノラル 1 本（`ReverbProcessor.process(input, outputLeft, outputRight, …)`）＝パンされない・インサートの前で分かれる（§3）。

**自前の Worklet の形**

- spessasynth_lib の出力は 16 本で固定（`_outputCount = 16`）、Worklet のプロセッサのクラスは外に出ていない＝継いで直す道は無い。core（`SpessaSynthProcessor`）を自前のプロセッサで包む。lib のプロセッサ自身が同じ core を Worklet の中で回している（sf3 の復号も）ので、動く環境であることは分かっている。
- 歌声と録音は Web Audio のノードで `masterBus` に入る（`previewHtml.ts` の `voicePlaced`・`AudioPlayer` の `place`）＝自前の Worklet のノードの入力に 1 本ずつ繋げば、同じストリップを通せる（伸縮や予約の仕組みは今のまま）。

### 8.2 信号の流れ

```
線（パート・コード行・歌声・録音）
   ─▶ トーン（low・mid・high）─▶ コンプ ─▶ volume ─▶ pan ─┬─▶ master（volume・pan）─▶ 出力
                                                          └─ reverb（送り）─▶ 室 ─▶ master
```

- 送りはフェーダーとパンの後（線を下げればリバーブも下がる・ミュートで消える）。室の入力はモノラル（左右の平均）、出力はステレオ＝音源は自分の場所に、響きは部屋全体に。
- 室は mix に 1 つ。インサートは線の中＝EQ を掛ければリバーブに送る音も変わる（§3 の「EQ を掛けてもリバーブの音は変わらない」が消える）。
- シンセの内蔵リバーブは切る（`reverbGain` 0）。コーラス・ディレイ（フォントの音色の一部）は今のまま effects の線で足す。
- master のトーンとコンプ、線ごとのディレイ、オートメーションはこの段に入れない。

### 8.3 室＝Dattorro のプレート（1997）を自前で

純粋な TS（mixCore の一員＝プレビュー・書き出し・lysc・Shosa で同じ音）。試作は `room.mjs` の `Plate`。「何秒鳴るか」だけで作る（`Plate.ofSeconds`＝短い室は板も小さくする）。インパルス応答で測った値（`rt60.mjs`）:

| 頼んだ秒 | 測った RT60 | 送りに対する響きのエネルギー | 左右の相関 |
|---|---|---|---|
| 0.4 | 0.43 | −0.3 dB | 0.000 |
| 0.7 | 0.70 | 0.0 dB | 0.000 |
| 1.2 | 1.17 | +0.4 dB | 0.000 |
| 2.2 | 2.15 | +0.9 dB | 0.000 |
| 4.0 | 3.81 | +2.0 dB | 0.000 |

- 響きの大きさは秒にほとんど依らない＝室を替えても `reverb` の数字の意味は変わらない。
- 重さ: 4 パート・室つきで実時間の 18〜35 倍（Node・静かな窓ではない＝桁だけ）。室は線の数に依らず 1 つ。
- ⚠️ 音の良し悪しは数字では言えない＝§8.5 のファイルをオーナーが聴く。変調（板の揺らぎ）は入れていない＝長い秒で金属的に聞こえたら足す。

### 8.4 文法の案（オーナーに見せる）

```
mix stage {
  room    time 1.8s
  melody  volume -3dB  pan 20L  reverb 30  low -2dB  high +3dB
  bass    reverb 10  comp 40
  voice melody  reverb 45
}
```

| 語 | 取る値 | 意味 |
|---|---|---|
| `reverb N` | 0〜100 | 室への送り。送りの量は (N/100)²＝100 で線と同じ大きさ・50 で −12 dB・25 で −24 dB（よく使う小さい側が細かい）。sf3 の今の量（−22 dB）は 28 あたり |
| `low`・`mid`・`high` | −12dB〜+12dB | 3 バンドのトーン: 200 Hz より下の棚・1 kHz の山（Q 0.7）・4 kHz より上の棚 |
| `comp N` | 0〜100 | つまみ 1 つのコンプ: N がしきい値を 0〜−40 dB に動かす・比 4:1・アタック 10 ms・リリース 150 ms・下がった分の半分を戻す |
| `room` の行 | `time 0.2s`〜`8s`・`volume` | 室。`time` は響きが 60 dB 下がるまでの秒、`volume` は響き全体の音量。行が無ければ `time 1.2s` |

- どれも今の行の文法のまま（1 行に設定は 1 回ずつ・ミキサーは効いている最後の行を書き換える＝`MixEditor.Set` はそのまま使える）。`room` は `score`・`audio` と同じ「行を始める語」（`room` という名前のパートは `part room`）。
- 画面: 各行にリバーブの小さなつまみ。トーンとコンプは行を開いたときに出す（行は増やさない）。`room` は Master の上の 1 行（`time` と音量）。
- **比べた形**:
  - トーンをパラメトリックに（`eq 250Hz -3dB`・`eq 3kHz +2dB q 2`・何本でも）: 細かく直せるが、同じ設定が 1 行に何回も現れる（行の規則の例外・ミキサーが書き戻す先が「何本目か」になる）・画面が帯の一覧になる。細かい EQ はプラグイン（段 4）に任せ、あとから `eq` を足しても今の 3 つとぶつからない＝**推しは 3 バンド**。
  - コンプを数字 2 つに（`comp -18dB 4:1`）: 正確だが、楽譜を書く人には 1 つのつまみのほうが使える。こちらも後から足せる＝**推しはつまみ 1 つ**。
  - 室を型で選ぶ（`room hall`）: 名前は実装の癖を約束にしてしまう。秒は誰が読んでも同じ意味＝**推しは秒**。

### 8.5 既定の音（オーナーの耳で決める）

`reverb` を書いていない行をどう鳴らすか。同じ 4 小節（ピアノ・ベース・フルート・ドラム）を Lab `sessions/p1422/reverb/ear/` に書いた（`sf3-*`＝MS Basic.sf3、`dls-*`＝OS の GM バンク。どれも音量は同じ規則で揃えた）。

| ファイル | 中身 |
|---|---|
| `*-1-today.wav` | 今の音（sf3 はフォントのリバーブ −25.3 dB・dls はリバーブなし） |
| `*-2-dry.wav` | 内蔵を切っただけ |
| `*-3-room0.7s-reverb30.wav` | 自前の室 0.7 秒・全部の行が `reverb 30`（響き −19.5 dB） |
| `*-4-room1.2s-reverb30.wav` | 1.2 秒・全部 30 |
| `*-5-room1.2s-reverb30-bass15.wav` | 1.2 秒・ベースだけ 15 |
| `*-6-room1.2s-reverb45-bass22.wav` | 1.2 秒・45（−14.6 dB） |
| `*-7-…`・`*-8-…` | 2.2 秒で 30 と 45 |

- **案 A（推し）: いつも自前の室。書いていない行は全部同じ既定の量**（歌声と録音のパートも。値と室の秒は上のファイルで決める＝仮に `reverb 30`・`time 1.2s`）。OS の GM バンクの人にも歌声にも初めて響きが付く。sf3 の人は「フォントが決めた楽器ごとの量」から「全部同じ量」に変わる。乾かしたい人は `reverb 0`。
- 案 B: いつも自前の室・既定は 0。mix を書かない限り全部乾いた音＝sf3 の人は今より乾く。
- 案 C: mix が `reverb`／`room` を書いたときだけ自前の室に替える。書かなければ今のまま。音は変わらないが、1 行書いた途端にほかの行のフォントのリバーブが消える＝誤解を招く。
- ベースだけ既定を下げるかは耳で（`4` と `5` の差）。下げるなら規則は「GM のベースの音色（33〜40 番）とドラムは半分」。

### 8.6 段取り

| 段 | 中身 | 門 |
|---|---|---|
| 6a ✅ | **自前の Worklet（音を変えない）**: core と mixCore を 1 つのプロセッサに。`PreviewSynth` は自前の約束で話す（音の時刻つきのイベント・サウンドフォントのバイト列・線の gain／pan）。lib は外す | ヘッドレスの Edge で前後の音を比べる（Lab `p1414/browser`・`p1416/browser` の項目が全部同じ値）・実物の VS Code |
| 6b | **mixCore にトーン・コンプ・室・送り**（純粋な TS と網）。書き出し（`renderNotes`・`mixIn`）と `lysc wav` が通す。書き出しは送りを曲の長さの 1 本に溜めて最後に室を通す（歌声と録音の送りも同じ 1 本に足す） | 網（インパルス応答の秒・トーンの周波数特性・コンプの静特性）・本物のシンセの書き出しの実測 |
| 6c | **文法と答え**: `MixPlanReader` に 6 つの語と `room` の行、`Mix.Lines[]` に値、`Mix.Room`。`MixEditor`・補完・ホバー・色。画面のつまみ | `MixBlockTests` ほか・毒・実物の VS Code |
| 6d | **プレビューの歌声と録音を Worklet の入力へ**（`voicePlaced`・`AudioPlayer.place` の行き先を替える）。`masterBus` の音量とパンも mixCore へ | ヘッドレスの Edge・耳 |

- 6a と 6b は文法に依らない＝訊かずに着手できる。6c は §7 の 10〜12 の答えの後。既定の音（§7 の 13）は 6b の実装が入ってから本物の曲でもう一度聴ける。
- **入ったもの（第1423）＝6a**: プレビューのシンセは自前の Worklet になった。`synthProcessor.ts`（殻＝core を音声スレッドの時計で作る・`out/synth/lys-synth-processor.js`）、`synthEngine.ts`（DOM も core も持たない部分＝頼みの型・MIDI のバイト列・頼みを core に渡して 1 ブロックを描く。全チャンネルを自分の線に描き `mixBlock` で足す）、`synthLink.ts`（ページ側の窓口）。出力はステレオ 1 本。フェーダーとパンはまだシンセのチャンネルの gain と pan（ストリップは全部 unity）＝音は変えていない。spessasynth_lib は依存から外した（ページ側のスクリプトは 424 KB → 75 KB）。
  - 確かめ: 網 `test/synthEngine.test.ts` 20 本。ヘッドレスの Edge で変更前（HEAD と lib 4.3.14）と変更後を同じページで比べた（Lab `p1423/browser`: `page-a`＝`p1414` の項目、`page-b`＝`p1416` の項目、どれも測定の揺れの内で同じ値）。音の時刻は Web Audio の発振器を基準に測り、前後で同じフレーム（`page-d`）。⚠️ `page-c` の「頼んだ時刻からの ms」は録り手（ScriptProcessor）の時刻の付け方で 8 ms ずれて見える＝基準の発振器と比べた値だけを読む。
  - 変わったこと: サウンドフォントでないファイルを渡すと、前は `loading` のまま止まっていたのが `failed` と言う（lib は失敗の答えを返さなかった）。
  - 未: 実物の VS Code（`MANUAL-CHECKS`）。Worklet の入力はまだ 0 本（6d で歌声と録音を繋ぐ）。
- **入ったもの（第1422）＝6b の前半**: `src/mixEffects.ts` の `Tone`（3 バンド）・`Comp`（つまみ 1 つ）・`Room`（秒で作る室）・`sendGain`。どれも何もしない設定ではビットまで素通し。網 `test/mixEffects.test.ts` 17 本（周波数特性・コンプの曲線と左右の連動・室の RT60 とエネルギーと左右の相関・48 kHz）、毒 18 本赤（Lab `p1422/poisons.ps1`）。**まだ誰も呼んでいない＝音は変わらない。** 残り（6b の後半）: 書き出し（`renderNotes`・`mixIn`・`mixInStereo`）と `lysc wav` が線ごとに通し、送りを 1 本に溜めて室を通す＝mix の値（6c）か既定の音（§7 の 13）が決まってから繋ぐ。
- ⚠️ コンプの追従（速く上がり遅く下がる）は正弦波の山より約 0.9 dB 下を読む＝`comp 50` の −6 dB の正弦波は −2.3 dB になる（静特性の式の −3.0 dB ではない・網はこの値）。
- ⚠️ 6a の危険: lib の `WorkletSynthesizer` が持っている細部（時刻つきの予約の列・`stopAll`・チャンネルを足す・バンクの入れ替え）を自前で持つことになる。`Player` と `PreviewSynth` が使っている呼び出しは 11 種（`noteOn`・`noteOff`・`programChange`・`controllerChange`・`pitchWheel`・`stopAll`・`addNewChannel`・`reset`・`setSystemParameter`・`soundBankManager` の足すと消す・`isReady`）。

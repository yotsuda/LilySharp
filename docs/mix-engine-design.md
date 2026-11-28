# 音のエンジンを 1 つにする・ミキサー・プラグイン（設計メモ）

2026-11-28・第1412。オーナーの目標「音楽ソフトウェアをひとつに統合するプラットフォーム」への最初の土台。
調査と実験は Lab `sessions/p1412/`（`split/split.mjs`）。実装は §6 の段 2 までと、段 3 の 2 つ目まで（`mix` の文法と再生の答え・第1415／エディタが mix を鳴らす・第1416＝§4.4）と、画面（第1417〜第1418＝§4.5）、エディタの言葉と文書（第1419＝§4.6）＝段 3 の 4 まで。その先は案で、§7 がオーナーに訊くこと。

## 0. オーナー決定（2026-11-28）

- DAW の機能を Lily# に足していく。最終の狙いは、音楽ソフトウェアのすべて（かほとんど）を 1 つにまとめること。
- ピアノロールは無くてもよいが、`score { }` の隣に `pianoRoll { }` を置く形は検討に値する。
- **VST を作らないという決定（2026-10-18・`playback-design.md` §6「No VST, by design」）は覆す**＝プラグインを Lily# の中で鳴らす。
  MIDI 出力（同 §6）は残す。

## 1. 今の音の経路（読んだ事実）

| 経路 | シンセ | 場所 | 音色 | 混ぜる所 |
|---|---|---|---|---|
| プレビューの再生 | spessasynth_lib（AudioWorklet） | webview | sf2・sf3・DLS | Web Audio のノード（`previewSynth.ts`・`recordingPlayer.ts`・`previewHtml.ts`） |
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
- 行はパートの名前で始める。歌声は `voice <part>`、録音は `recording`、全体は `master`（案）。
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

1. ミュートは保存しない側（Listen）に置く。
2. パンの書き方は `20L` / `20R`（`pan 20L`）。
3. mix の選択欄はミキサーのパネルの先頭に置く。

### 4.4 エディタが mix を鳴らす（第1416・段 3 の 2）

Claude が決めた点（違えば直す）。画面はまだ無い＝フェーダーは 100% のまま、その下で mix が掛かる。

- **音量**: 線は「フェーダー × mix の gain」で鳴る。200% × `+6dB` は 4 倍。どちらかが 0 なら無音で、フェーダーの 0% と同じ扱い（音符は一覧から外れ、歌声は楽器に譲る）。
- **パンの法則は 1 つ**＝シンセのチャンネルの `pan`（§2 の実測: 真ん中は何もしない・片側いっぱいで自分の側が +3.01 dB、逆側は無音・半分で +2.32／−5.33 dB）。
  - パートとコード行: チャンネルの `pan`（音符の `X`・`toEvents` の `pan`）。プレビューも書き出しも同じイベント。
  - 歌声・録音・master: 同じ 2 つの係数（`playbackCore.panGains`）を左右に掛ける（プレビューは `webview/masterBus.ts` の `panStage`、書き出しは `mixIn`・`mixInStereo`・`panFile`）。
  - ⚠️ シンセのリバーブは共通の 1 本で、パンされない＝片側いっぱいでも逆側に −20 dB ほど残る（センドのリバーブを作る段 3 の 6 まで）。
- **渡し方**: 答えの `Mix` を拡張が線ごとの表にしてページへ渡す（`playbackCore.mixLevels`→`playbackData` の `mix`: `parts` は答えの `Parts` の名前、`voices` は歌うパート、`recording`、`master`）。`{}` は「何も決めていない」＝全部の線に真ん中と言い直す（消した `pan` がシンセに残らない）。
- **再生中の書き換え**: gain と pan は鳴っている線にその場で届く（`applyLevels`・`Player.setPlace`）。無音との境をまたぐときだけ、そこから弾き直す。
- **master**: ページの音（シンセ・歌声・録音・オシレーター）はどれも 1 本のバス（`masterBus`）を通って出る。`master volume` はプレビューだけ＝書き出しはファイル全体を自分の音量に揃える（`fileLevel`）ので効かない。`master pan` は両方に効く。
- **書き出し**: サーバーが job ごとに `Mix` を載せる（`PlaybackExport.Mix`）＝書き出すテキスト自身の mix で、プレビューが開いていなくても掛かる。ステム（`stems-api-design.md`）には掛けない（混ぜる前の線）。
- **MIDI 出力とオシレーター**: gain はベロシティ（フェーダーと同じ）、パンは無い。`.mid` と `lysc wav` は変わらない。
- **未**: 頼みの `mixName`（試聴）は選択欄と一緒に段 3 の 3。score に無いパート（Extra）をミキサーで鳴らしたときに mix の行が当たるかは未確認。
- **確かめ**: 網（`playbackCore.test.ts`「the file's mix under the practice menu」・`previewLiveLevels.test.ts`・`audioRenderCore.test.ts`・`ExportRequestTests`）。毒 21 本赤（Lab `p1416/poisons.ps1` の 20 本と C# の 1 本）。本物のシンセの書き出し（`p1416/export/pan.mjs`: `-6dB` が −6.00 dB・`100L` が +3.00／−21 dB・`+6dB` × 50% が −0.02 dB）。ヘッドレスの Edge（`p1416/browser`: Worklet の線の pan・再生中の `setPlace`・`panStage`・バス）。実物の VS Code は未実行（`MANUAL-CHECKS`「`mix { }` が聞こえる」）。

### 4.5 ミキサーが mix を書く・mix を選ぶ（第1418・段 3 の 3）

§4.2 の案を実装した形。細部は Claude が決めた（違えば直す）。

- **Mix のグループ**（Tempo の下・畳まない）: 選択欄、**Use in This Score**（試聴中だけ出る）、**New…**、Master の行。
- **選択欄**: `(Default)`（ファイルの名前なしの mix）と名前つきの mix。その score が指すものに「— this score」と付く。初期値はいつもその score の mix。別のものを選ぶと**試聴**＝その mix で鳴り、フェーダーとパンはその mix のブロックを書く。score のテキストは変わらず、下に「Trying stage — …」と出る。score かファイルを切り替えると自分の mix に戻る。選んでいた mix が消えたら自分の mix に戻る。
  - サーバーへは頼みの `mixName`（`requestPlayback`・`requestParts`・書き出し）。`(Default)` はそのままの綴りで渡す（`MixPlanReader.DefaultChoice`＝mix の名前は識別子なので衝突しない）。
- **Use in This Score**: score の `mix` の項目の名前を書く。項目が無ければブロックの先頭に `mix NAME`（項目が行ごとに書いてあるスコアでは自分の行に）。`(Default)` へ戻すときは名前を消す（項目が上書きの行を持っていればそれは残る）。`score` ブロックの無いファイルでは断る。
- **New…**: 名前を訊き（VS Code の入力欄）、いま聴いている mix の行を写した `mix NAME { }` を、最後の mix の後ろ（無ければ最初の score の上）に書く。書いたらその mix が試聴中になる＝元の mix に触らずにいじれる。既にある名前・識別子でない名前・`volume`／`pan` は断る。
- **フェーダーとパン**: 行ごとに 1 組（パート・コード行・歌声・Recording・Master）。動かしている間はその値で鳴り（ページの `rawMix` に先に入れる）、離すと `lilysharp/mixEdit` の編集を文書に当てる＝1 回の「元に戻す」で戻る。歌声の行はパートの行（`voice PART`）なので、同じパートの歌い手の行は一緒に動く。録音の「パート」（Orecchiante のステム）のフェーダーは mix の線ではない＝保存しないまま。
- 書けなかったとき（`using` で読んだファイルの mix・閉じていないブロック・打っている最中に版がずれた）は理由を出して、フェーダーをテキストの値に戻す。
- **書き出し**は試聴中の mix で鳴る（`ExportParams.MixName`・1 つの score の書き出しだけ。全 score の書き出しは各自の mix）。
- **Reset All** は mix に触らない（§7 の 6）。保存しないフェーダーの値（`practice.levels`・`voiceLevels`）はもう誰も書かない＝配管だけ残っている。
- **未**: 「stage（2 つの score が使用）」の表示。Mix／Listen の見出し（グループの名前は Tempo・Mix・Score・Recording のまま）。mix の削除と名前の変更（テキストで）。
- **確かめ**: 網（`MixEditorTests`・`ExportRequestTests`・`previewLiveLevels.test.ts`）、毒 18 本赤（Lab `p1418/poisons.ps1`。緑の 1 本は効かない上限の保険）、**実物の VS Code で 16 項目**（Lab `p1418/vscode-e2e`: ページのスクリプトにエラーなし・答えの mix と一覧・フェーダー・選んだ mix への書き込み・Use in This Score・New… と 1 回の元に戻す・断りの文）。⚠️ その試験はページのボタンを押していない（ページの頼みを拡張へ直に渡している）＝見た目と手触りは `MANUAL-CHECKS`「ミキサーが mix を書く」。

### 4.6 エディタの言葉（第1419・段 3 の 4）

補完・ホバー・色は 1 つの読み（`MixPlanReader.WordsOf`＝`Rows` と同じ歩き）の上に立つ。Lsp の家は `LilySharpLanguageServer.Mix.cs`、網は `MixEditorWordsTests`。細部は Claude が決めた（違えば直す）。

- **補完**:
  - トップレベルの `mix ▮`: 形の一覧＝`{ }`・全パートとコード行を `0dB` で並べた `{ … }`（受け入れても音は変わらない）・`NAME { }`。
  - score の中の `mix ▮`: 名前つきの mix と `{ }`（ファイルの mix の上に重ねる行）。
  - ブロックの中: 開いている行がまだ書いていない設定（先頭）→ まだ行の無い線（パート・`chords`・`voice`・`recording`・`master`）。`chords` はコード行があるとき、`voice` は歌詞か `singer` があるときだけ出す。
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
- **スクリプトがすること**: 混ぜること全部（線の音量とパン・声の音量とパン・master のパン・ファイルの音量）＝実装は 1 つ。
- **Node が無いとき**: MeltySynth で書き、stderr に 1 行（終了コード 0）。`--mix`・`.sf3`・DLS は理由つきで断る。`--node` や `LILYSHARP_NODE` が名指したファイルが無ければエラー（PATH の node に黙って替えない）。
- **確かめ**: 網（`NodeRenderTests` 16 本・`PlaybackWireTests`・TS 4 本）、毒 19 本赤（Lab `p1421/poisons2.ps1`）、実物（Lab `p1421/wav`: `.sf3` で `melody volume -6dB pan 60L` が左 −10.68／右 −20.24 dB＝第1420 の実験と同じ値、`--mix loud` は −11.02／−10.96 dB、VS Code の `Code.exe` を `--node` にしても同じ値）。⚠️ Node のある脚でしか通しの網は走らない（CI の C# の脚は Node の描画を通らず戻る＝この PC では走って毒で赤くなる）。
- **未**: `lysc mp3`。`lysc wav` を拡張の中から呼ぶ道具に `--node <Code.exe>` を渡すこと（今は PATH の node を探す）。録音（`recording` の行）は lysc では混ぜない。

2. **描画のスクリプト**: `editors/vscode/src/lyscRender.ts`（esbuild の 2 つ目の入口）→ 1 ファイル `lysc-render.js`。入力は JSON（job の列・サウンドフォント・形式）。やることは拡張の「プレビューを開いていない書き出し」と同じ＝`exportPlan(notes, parts, beats, null, extra, mixLevels(mix))` → `renderAudioFiles`。置き場は lysc の隣（拡張の `server/` と、lysc の配布物）。
3. **`lysc wav`**: 隣に `lysc-render.js` があり Node が見つかれば（`--node`・`LILYSHARP_NODE`・PATH の `node` の順）それで描く。無ければ今の MeltySynth で描き、stderr に 1 行そう言う（終了コードは成功）。sf3 と DLS は Node のときだけ読める（無いときの断りの文は今のまま）。`--mix NAME`（`--score` と同じ形）。`--singer` の声は job の `Voices` に WAV のパスで渡し、混ぜるのは Node 側（`WavRenderer.RenderWithVoices` は簡易の音の側に残る）。
4. `.mid` は mix を読まないまま（`--mix` は `wav` だけ）。`lysc mp3` は同じ道で足せる＝別に決める。
5. **確かめ**: C# の網（job の JSON の形・`--mix`）・TS の網（スクリプト）・通しの 1 本（Node のある脚で `lysc wav` → 左右の比）。配布は `release.yml` の 2 か所（lysc の zip・拡張の `server/`）と `Deploy-Lsp.ps1`。

**訊くこと（急がない）**: 端末から lysc を打つ人には Node が要る（無ければ簡易の音）＝`lysc wav --help` と CHANGELOG にそう書いた（第1421）。それだけでよいか。拡張の中から呼ぶ道具は VS Code 自身を Node として使える。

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
     - 残り（ページと拡張・未着手）: ページが持つ mix は `previewHtml.ts` の `rawMix`（`takeMix`）で、音は `partLevel`／`voiceLevel`／`recHeard`／`tellMix` の 4 か所を通る＝フェーダーが mix を書くようになったら、フェーダーの値（`practice.levels`）と mix の gain の掛け算を「mix だけ」に替える所もここ。拡張はページの頼みを `lilysharp/mixEdit` に渡して `WorkspaceEdit` を当てる（型は `editCommands.ts` の `spreadRepeatSigns`。`Version` が今の文書と違えば当てない）。`Mix.Names`・`Mix.Own`・`Mix.Name` は拡張が受け取って捨てている（`extension.ts` の `mixLevels(pb.Mix)`）＝選択欄にはこれをページへ渡す。試聴は頼みに `mixName`（`requestPlayback` と書き出しの 2 つ。書き出しは `ExportParams` にまだ無い）。**Use in This Score**（score に `mix NAME` を書く編集）はまだ無い。
     - ✅ **ページと拡張（第1418）＝§4.5**。上の「残り」は選択欄の使用数の表示を除いて済み。`lilysharp/mixEdit` には `action`（`set`／`use`／`new`）が付いた。
  4. ✅ エディタの言葉（第1419・形は §4.6）: 補完（`mix` の中の行・設定・値、score の中の `mix NAME`）・色・ホバー。SYNTAX_REFERENCE・GRAMMAR_FOR_LLM・両 CHANGELOG・site（`manual-body.html` の Mix の節・`editor-body.html` のパネルの表）もここで書いた。
  5. ✅ CLI の `--mix NAME` と、`lysc wav` をエディタの音にする（第1421・オーナー決定 2026-11-28・形は §4.7）。
  6. インサート（EQ・コンプ）とセンドのリバーブ（`reverb`）。自前の Worklet が要る（§2）。
- `lysc wav` は Node の描画を呼ぶ（第1421・§4.7）。MeltySynth は Node が無いときの代わりに残る。

## 7. オーナーに訊くこと

1. （済み: 段 1 はオーナーの「続けて」で着手・第1413）
2. （済み: 第1414 で替えた。オーナーの「続けて」を受けて Claude の推す既定で進めた＝違えば戻す。`practiceNotes` に `lines` を渡さなければ元のベロシティ）
3. `mix` の文法と画面は §4 の案でよいか（§4.3 の 3 つ）。
4. プラグインの形式: CLAP と VST3 の両方か、どちらが先か（段 4 の前でよい）。

**画面（段 3 の 3）の 4 点＝オーナー決定 2026-11-28（第1418・どれも Claude の推しのとおり）**

5. **Score のグループのフェーダー**は保存しない Listen 側に残す（今のまま・mix の上に掛かる倍率）。
6. **Reset All** は Listen 側（テンポ・メトロノーム・ソロ・ミュート・グループのフェーダー）だけを戻し、mix には触らない。フェーダーのダブルクリックはその行を `0dB` と書く。
7. **パン**は各行のフェーダーの右の短いスライダー（ダブルクリックで `C`・値は `20L` の形）。
8. **フェーダーの目盛り**: 動きは今のまま（0〜200% の直線）で、表示は dB（100% が `0dB`・200% が `+6dB`・0% が無音＝`-60dB`）。歌声のフェーダーも同じ幅。
9. **オーナーの指摘（同日）「`mix <name> { }` と名前をつけて複数定義できる文法が活かされていない」**＝選ぶ側（選択欄・試聴・Use in This Score）を同じ便で入れ、画面から名前つきの mix を増やす **New…** を足した（§4.5）。

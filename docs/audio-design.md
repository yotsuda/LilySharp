# 録音を聴きながら直す（設計メモ）

> ⚠️ **2026-11-30（オーナー決定）: 画面の語は Recording → Audio**。ミキサーのグループ AUDIO・mix の行 `audio`（`mix-engine-design.md` §4.18）に合わせ、コマンドの名前も **Convert Audio to Lily# (.lys)… (Preview)**・**Attach Audio…**・**Locate Audio…**・New Score の **Audio (MP3, WAV, …)…**・設定の節 **Audio**・ボタン **Play the Audio Too** に替えた。**2026-12-04（オーナー決定「内部の識別子も直してしまいたい」）: 内部も Audio に**＝コマンド ID `lilysharp.convertAudio`・`lilysharp.attachAudio`、設定 `lilysharp.audio.fetchLyrics`、LSP の `lilysharp/decodeAudio`、ファイル `audio.ts`・`audioCore.ts`・`webview/audioPlayer.ts`、隣のファイルを読んだものは `AudioSidecar`（`parseSidecar`・`sidecarPathFor`）。stems API は stemsVersion 2、Link API は linkVersion 2（旧名は受け付けない）。下の本文の古い名前は当時のまま（ファイル名と識別子は置き換えた）。

Orecchiante の REQUESTS #4（2026-11-15・`C:\MyProj\Orecchiante\docs\repro\lilysharp-requests-2026-11-15-listening.md`）と、
REQUESTS #1（録音を `.lys` に変換するメニュー）を 1 つの道にする設計。目標はオーナーが長年使っている
Transcribe!（Seventh String）と同じ体験を Lily# のプレビューで（用途の中心はエレキベースの耳コピ）。

## 1. オーナー決定（2026-11-15・第1283）

1. **音源と `.lys` の紐づけは、`.lys` の隣のファイルだけに置く。`.lys` には何も書かない。**
   - 隣のファイルは Orecchiante の `<名前>.orecchiante.json`（SIDECAR.md 形式 1）を広げたもの（形式 2＝人が直してよい）。
     音源は同じフォルダのファイル名（パスは持たない）。小節の時刻・人が確かめた印・拍・section のマーク・
     名前つきのループ・調律のずれ（セント）もここ。
   - 理由: 小節の時刻は音楽ではなくその録音の情報（パス 1 行だけ `.lys` に書いても数は別に要り、置き場所が 2 つになる）。
     `.lys` は人に渡す物で、音源は大きく著作物のことも多く、パスは機械ごとに違う。隣のファイルを消せば機能ごと消え、`.lys` は一字も変わらない。
   - Orecchiante を使わずに人が録音を選んだときも、Lily# が同じ形のファイルを作る（Transcribe! のように小節を人が打つ所から始める使い方も同じ道）。
   - `.lys` の名前を変えたら、拡張がリネームを拾って隣のファイルも変える（紐づけを切らない）。
2. **音源が無いとき、VS Code の UI には何も出さない。** 入口はボタンを置かない所だけ（§2）。
   隣のファイルがある `.lys` のプレビューにだけ録音の UI が現れる。
3. **小節マークはプレビューのヘッダ（ツールバー 1 行）の下に出す、畳める帯。** 役目を分ける:

   | 場所 | 役目 |
   |---|---|
   | 楽譜 | 「どの小節か」。小節を押すとそこから録音が鳴る・範囲を選んでループ・鳴っている小節を追う。浄書の絵には何も描き足さない |
   | ヘッダの下の帯（録音があるときだけ・畳める） | 「録音のどこか」。波形と小節・拍・section のマーク・再生位置。M・B・S で打ち、ドラッグで直す。人が確かめたマークは濃く、確かめていないマークは薄く。ループの範囲 |
   | ツールバー（1 行のまま） | 足すのは 2 つだけ: 鳴らす物の切り替え（楽譜の音／録音）と、録音パネルを開くボタン（Practice と同じ形。速度・セント単位の音高・オクターブ・音高と速度の連動・EQ） |

   楽譜には時間の軸が無い（小節の幅は音符の数で決まる）ので、マークを打つ・直す・テンポの揺れを見るのは帯の仕事。
   帯は再生位置のまわりを拡大して見せ、全体は細い全景で示す（3 分の曲を 600px に並べると 1 小節が約 6px で打てない）。
   下のパネル（ターミナルの場所）に出す案は、楽譜から目が離れるので採らない。

4. **（2026-11-15・同じ便）伸縮のエンジンは Signalsmith Stretch（MIT・公式の Web 版を同梱）。**
5. **m4a は (a)**: Windows では LSP（.NET）が Media Foundation で復号し、拡張の保存場所（`globalStorageUri`）に置いて webview に渡す。
   mac／Linux の m4a は最初の版では受けない（受けないと言う）。wav・mp3・flac・ogg は webview が自分で復号する（§3 で実測）。
   **（2026-11-27・Orecchiante の依頼 31）macOS でも受ける**: LSP が AudioToolbox（ExtAudioFile）で復号する（`LilySharp.Lsp/AppleAudioDecoder.cs`・Orecchiante の `Apple.cs` と同じ読み方）。
   エンコーダの無音は ExtAudioFile がファイルの言うとおり飛ばすので、Windows のような頭の切り取りはしない。wma は macOS に復号器が無いので受けない。
   Lily# は Mac で動かしていない（CI の `macos-audio` が `AudioDecoderTests` のクリックの位置を確かめる）。Linux は今も受けない。
6. **最初の版は §4 の 1〜4。**
   小節を打つ操作について（オーナー 2026-11-15「Transcribe! を意識しすぎな感じもするが、便利な機能だから拝借してよい」）:
   Lily# では意味が違う＝Transcribe! は打った所に小節を**作る**が、Lily# の小節は `.lys` が持っていて、打つのは
   「楽譜の次の小節は録音のここから」と**合わせる**操作（小節の数は楽譜が決め、録音がそれに揃う）。だから
   VS Code のコマンド（仮名 `Lily#: Mark Bar Line Here`）にし、キーは既定の割り当て（プレビューにフォーカスがあるとき）で、
   利用者が `keybindings.json` で変えられる。M に固定しない。

7. **（2026-11-16）楽譜と録音を同時に鳴らす。音量の釣り合いが要（オーナー「音源が大きすぎて lys の音が聴こえなかったり、その逆があると機能全体が使えない」）。**
   - Practice のパネルの Parts の列に「Recording」の行（オン／オフのトグル＋フェーダー・パートと同じ形）。隣のファイルがある譜面でだけ出す。オンなら ▶ で楽譜と録音が一緒に鳴る。パートを全部オフにすれば録音だけ。「Reset faders」は録音も 100% に。
   - **同じトグルとフェーダーを録音パネルの一番上にも出す**（オーナー決定・2 か所は同じ値を見せる）。
   - **ツールバーの波形のボタン（録音で鳴らす切り替え）は外す**（オーナー決定。`d7575015a` の「押せば鳴る」はそれまでのつなぎ）。録音パネルのボタンは残す。
   - Tempo のスライダーは両方に効く（録音も同じ倍率で伸縮・音高は保つ）。
   - 楽譜の音符の時刻を、隣のファイルの小節の秒で小節ごとに伸び縮みさせて、録音の揺れに合わせる（S4 の小節 ↔ 秒の対応）。小節の位置が無い譜面（Attach しただけ）は録音だけが鳴る。
   - 未決（Claude の案・オーナーの返事待ち）: 「音高と速度を連動」をオンにすると録音の速さが変わる＝楽譜の再生もその速さに合わせる（録音を基準にする）。

## 2. 入口（メニュー）

- 録音を `.lys` に変換するメニューは **Lily# が持つ**（オーナー決定 2026-11-15・第1264: 名前「Convert Recording to Lily# (.lys)…」・
  Windows 以外では出さない）。**同日・第1284 のオーナー決定で変えた**: D3 を待たずに今作る・Windows では Orecchiante が無くても出し、
  実行したときに無ければ拡張のインストールを勧める（Calamo の「Convert Image/PDF…」と同じ形）。実装は `src/orecchiante.ts`・`orecchianteCore.ts`（`da1d1caac`）。
  ⚠️ `yotsuda.orecchiante` は Marketplace に出ていない（2026-11-15）＝「Install Orecchiante」は今は拡張の検索を開くだけ。今の Orecchiante の拡張の
  `orecchiante.transcribe`「Orecchiante: Transcribe Recording to Lily# Chord Chart (.lys)… (Preview)」は仮置きで、
  Lily# のメニューが出た版で外してもらう（REQUESTS で知らせる）。
- 音源ファイルの右クリックとコマンドパレットに 2 つ:
  - **Convert Recording to Lily# (.lys)… (Preview)**（「(Preview)」はオーナー決定 2026-11-15。Calamo のメニューも 2026-11-18 のオーナー決定で「(Beta)」から「(Preview)」に揃えた）— Windows と macOS では Orecchiante が無くても出す（`lilysharp.orecchianteAvailable || isWindows || isMac`＝Calamo の条件に macOS を足したもの。macOS はオーナー決定 2026-12-28：サイトが Mac でも勧めると書き、項目が無かった）。無ければモーダルのダイアログで拡張を勧め、入れたらそのまま録音を選ぶところへ進む（2026-12-28：右下の通知は New Score の選択のあとで見落とされた）。`.lys` と隣のファイルを作って開く。
  - **Attach Recording…** — 今ある `.lys` に録音を紐づけ、隣のファイルを作る（Orecchiante は要らない）。
- どちらも結果は「隣のファイルがある `.lys`」＝その先の帯とパネルは 1 つの道。
- **（オーナー要望 2026-11-16）変換した直後のプレビューは Recording がオンで始まる**＝▶ で録音が鳴る。変換が譜面に印を付け（`recording.ts` の `markJustConverted`）、音を送る最初の 1 回に `turnOn` を添える。以後は Practice のトグルが決める（Attach Recording… と、開き直した譜面はオフで始まる）。

## 3. 測ったこと（2026-11-15・第1283・Lab `sessions/p1283/stretch`）

実録音（Orecchiante `scratch/d3/real` の P001・section D の 8 小節 14.2 秒）を 4 通りに変えて、3 つのエンジンで書き出した:
+1200 セント／0.5 倍速／0.5 倍速＋1200／+30 セント。手本として「連動オン」（再標本化だけ・ffmpeg の soxr）も書いた。
聴き比べは `listen.html`（wav は Lab の gitignore が落とす＝`scripts/` で作り直す）。

| | Signalsmith Stretch | SoundTouch | Rubber Band |
|---|---|---|---|
| ライセンス | MIT | LGPL-2.1 | GPL（商用あり） |
| Web の形 | 公式の `signalsmith-stretch`（npm 1.3.2・114 KB・WASM＋AudioWorklet）。バッファの再生・`rate`・`semitones`・`loopStart`／`loopEnd`・予定した変更（`schedule`）が最初から入っている | `soundtouchjs`（純 JS・`PitchShifter` は ScriptProcessor＝非推奨。AudioWorklet は別パッケージ） | Web 版は調べていない（ここでは ffmpeg 内蔵の R2 で書き出した） |
| 重さ（14 秒の処理、1 コア） | 0.26〜0.57 秒（約 2%・ヘッドレス Edge の OfflineAudioContext） | 0.03〜0.08 秒 | 0.5〜1.5 秒（ffmpeg 込み・pitchq=quality） |
| アタックの一致（音高だけ変える側・1 が最良） | +1200: **0.945**・+30: **0.981**（手本と同じ） | 0.862・0.879 | 0.859・0.964 |

- 拡張は GPL-3.0-or-later なので 3 つとも同梱できる。
- スペクトルの距離（dB）は測り方そのものの底が約 6 dB で、0.5 倍速の尺度も「良い伸縮」を表せていない＝差は判断に使わない（`metric.txt`・`scripts/metric.py`）。スペクトログラムでは SoundTouch は立ち上がりが二重、Rubber Band（R2）は低い帯がぼやける（`pic/all-p1200.png`）。
- **実物の VS Code（1.146・Electron 43）の webview の中で**（`vscode-e2e/run.js`・`result.json`）: `decodeAudioData` は wav・mp3・flac・ogg（Vorbis）が OK、**m4a（AAC）と opus は失敗**。Signalsmith の AudioWorklet は動く（4 秒を 77 ms）。
- +1200 の出力はピークが 1 を超える（1.177）＝音高を変えるときは余裕（例 −6 dB）かリミッターが要る。

**推奨: Signalsmith Stretch。** MIT・公式の Web 版・ループと予定した変更が入っていて、測った中で音高のずれ方が手本に一番近く、重さは 2%。最終の判断はオーナーの耳（`listen.html`）。

## 4. 最初の版の案

1. 入口: 「Attach Recording…」（wav・mp3・flac・ogg）と、Orecchiante の `x.orecchiante.json` を読むこと。変換メニューは D3 の後（§2）。
2. ツールバー: 鳴らす物の切り替え（楽譜の音／録音）と録音パネル（速度・半音とセント・オクターブ・連動のオン／オフ）。
   - **楽譜の移調に録音がついて行く**（オーナーの決定 2026-11-16）: 録音は楽譜の書かれた調で録られたものとして、ファイルの `transpose` と描く score の `transpose` の半音だけ、パネルの高さに足して鳴る（速度は変えない。連動オンでも stretch）。パネルに `Chart +2` の行。LSP `lilysharp/svg` の `ChartTranspose`。楽譜の絵を表示だけ移調する案は取り下げ（画面と PDF が食い違う事故のもと）。
   - **録音の場所**（Orecchiante の依頼 6・オーナー決定 2026-11-16＝「隣のファイルはファイル名だけ」を改めた）: 隣のファイルの `audio` は、録音が楽譜の隣ならファイル名、別のフォルダなら楽譜のフォルダからの道（`../Music/x.mp3`・区切りは `/`）、ドライブが違えば絶対パス（`audioCore.ts` の `audioRef`／`resolveAudio`）。変換は毎回書き出すフォルダを尋ね（初期値は録音のフォルダ）、録音は写さない（0.3.0 より前の Orecchiante のときだけ写す）。Attach Recording… も写さない。見つからないときは「Locate Recording…」で選び直す。録音を動かしたり名前を変えたりすると、ワークスペースの隣のファイルを書き直す。楽譜を別のフォルダへ動かすと、隣のファイルが付いて行き、道を書き直す。
   - パネルの設定（速度・オクターブ・半音・セント・連動）は録音ごとに `workspaceState` へ自動で保存し、次に開いたとき戻す（recording.ts `keepAudioSettings`）。
   - ★ **2026-11-19 オーナー決定＝パネルに残すのは Octave だけ**（上の 2 行と §2 の「速度・半音とセント・連動」より新しい）: Speed・Semitones・Cents・Pitch with speed・`Chart +2` の行は撤去。遅くするのは Tempo（楽譜と録音が一緒）、移調は楽譜の `transpose`（録音がついて行くのは今までどおり・行だけ消した＝Octave の行のツールチップが移調の量を言う）。**Octave は残す**（オーナー: エレキベース奏者＝低い音は音程が分かりにくく、1 オクターブ上げると分かる。使用頻度が高い）。保存は録音ごとに `{ octave }`（前の版の speed・semitones・cents・linked は読まない）。`audioCore.ts` の `AudioSettings` は `{ octave, chart? }`、`audioPlan` はどちらも音高だけに掛け、速さは Tempo だけ。⚠️ Tempo の下限は 50%（Speed は 25% まであった）。
   - ★ **調律（`tuning`）は使わない＝見送り（オーナー決定 2026-11-19）**。同じ日に 3 つの形を試して、全部やめた:
     - ⑴ **自動で A440 に戻す**（`tuning` の分だけ音高と速度を一緒に＝伸びたテープを当時の演奏に戻す。旧「Cents ＋ Pitch with speed」の置き換え）→ やめた。オーナー: 「昔の演奏は、そもそもチューニングがくるっている場合もある」＝Orecchiante は A440 からのずれを測るだけで、テープの伸びと元の調律を見分けられない。
     - ⑵ **「Tune to A = 440」のボタン**（既定オフ・±10 セント以上のときだけ出す）→ 作って、消した。きっかけは「今宵の月のように」（1997 年・`tuning` 4）でボタンが出たこと。閾値で隠した後、オーナーが「本当に必要な機能なのか」と問い、除去を決めた。
     - ⑶ **楽譜の音を録音の調律に合わせ、その高さ（「A ≈ 443 Hz」）を練習する人に見せる**（クラシックの A = 442 への対処としてオーナーが出した問い）→ 作らない。理由: ⒜ 困った場面がまだ無い ⒝ Orecchiante の `tuning` を確かめたのは 24 曲だけで、RWC のスタジオ録音が −9〜+4 と読まれる＝442（約 +8 セント）と 440 を見分けられず、読み違えに合わせるとかえって濁る ⒞ 楽譜の音を数セント動かすには音源（SoundFont）・歌声（Cantoria）・MIDI 出力・書き出しの全部に手が要る（手段は未調査）。
     - **再検討の条件**: 10 セント以上ずれた録音を実際に練習に使って困ったとき／Orecchiante の測定を既知の録音（440・442 など）で確かめられたとき。そのときの形の第一候補は「基準は 1 つ・動かす側を選ぶ」＝録音を 440 に動かす（調律を変えにくい楽器向け）か、楽譜の音と自分の楽器を録音に合わせる（高さを表示）か。Orecchiante は `tuning` を書き続けている（隣のファイルの項目はそのまま・Lily# が読まないだけ）。
3. 楽譜: 小節を押すとそこから録音、選んだ範囲はループ（今の Practice の Loop と同じ選び方）。
4. 帯: 波形・小節のマーク・再生位置。**M で小節を打つ・ドラッグで直すまでは最初の版に入れる**（Orecchiante を使わずに録音を付けた人は、小節を打たないと小節から鳴らせないため）。
5. 次の版: 拍（B）・section（S）・範囲のテンポ・名前つきのループ・EQ とカラオケ・ショートカットの設定・ペダル。

**決めてほしいこと**: ⑴ エンジン（推奨 Signalsmith）／⑵ m4a の扱い＝(a) Windows では LSP（.NET）が Media Foundation で復号して拡張の保存場所（`globalStorageUri`）に置く・mac／Linux の m4a は最初の版では受けない、(b) Orecchiante が入っているときだけ受ける、(c) 最初の版は m4a を受けない／⑶ 最初の版の範囲（上の 1〜4）。

## 5. 段取り（最初の版）

段ごとに網を付け、段の終わりで full と拡張のテストを回す。手本は歌い手の声（外から来た音のバッファを楽譜と同期して鳴らす道・`previewHtml.ts` の `voice`／`playVoiceSample`）。

| 段 | 中身 | 確かめ方 |
|---|---|---|
| S1 | 隣のファイルの読み書き（純粋な TS・`audioCore.ts`）: `.lys` の隣の `<stem>.orecchiante.json` を探す・形式 1 を読み形式 2（`byHand` ほか）を書く・小節（form をたどった演奏の順）↔ 録音の秒の対応（弱起・反復・最後の小節が録音より長い形） | `editors/vscode/test` の単体の網 |
| S2 | 「Attach Recording…」（コマンドパレットと音源の右クリック）・`.lys` のリネームで隣のファイルも変える・m4a は LSP の Media Foundation で復号（Windows）して `globalStorageUri` に置く | 網＋`--extensionTestsPath` で実物の VS Code |
| S3 | webview の録音の再生: Signalsmith を同梱（`LICENSE` と NOTICE）・秒から鳴らす・ループ・速度・半音とセント・オクターブ・連動のオン／オフ（オンは再標本化）・余裕かリミッター。ツールバーの切り替えと録音パネル（隣のファイルが無ければ出ない） | 網（`previewToolbar` の型）＋OfflineAudioContext で書き出して測る |
| S4 | 楽譜の小節を押すとそこから録音・選んだ範囲はループ・再生位置の小節を追う（録音の秒 → 小節） | 網＋実物 |
| S5 | 帯: 波形・小節のマーク（人が確かめたものは濃く）・再生位置・再生位置のまわりの拡大と全景・`Mark Bar Line Here`・ドラッグ。書いたら隣のファイルの `byHand` | 網＋実物（CDP か `--extensionTestsPath`） |
| S6 | `MANUAL-CHECKS`・CHANGELOG・Orecchiante の REQUESTS への返事（m4a は Lily# が自分で復号するので PCM を渡してもらう必要はない・形式 2 の項目の合意） | — |

**S4 の実際の形（第1285・§1 7 と一緒に）**:
- 録音は Practice の Parts の最後の行（`Recording`・トグル＋フェーダー）と録音パネルの一番上（`audioOnBtn`・`audioLevelSlider`＝同じ値）。ツールバーの波形のボタンは外した。
- オンで隣のファイルの小節が楽譜の小節と同じ数なら（`timeWarp`）、楽譜の音符・拍・最後の小節線を小節ごとに録音の秒へ写し（`warpNotes`／`warpBeats`＝小節の中は直線・最初の小節の前と最後の小節の後はその小節の速さ）、録音はその時計で鳴る（`startAudioAlong`: リストの offset の「演奏の時刻」×速さ＝録音の秒・同じ `AudioContext` の時刻に始める）。だから小節のクリック・選んだ範囲・ループ（録音も同じ秒を巡る）・Count-in（録音はその間も流れる）・途中のシークは楽譜の仕組みのまま両方に効く。
- ★ **速さ（2026-11-20 オーナー決定・下の行より新しい）: 録音は伸ばさない＝録音の秒が基準**。録音は Practice の Tempo の倍率だけで鳴る（100% なら伸縮のエンジンを通らず元のまま）。楽譜の音は小節ごとに録音へ写すので、平均の速さも録音に付いて行く。楽譜のテンポを書き換えても録音の速さは変わらない。`warpFit` は消した。きっかけは Shosa の依頼 3（`C:\MyProj\Shosa\docs\repro\lilysharp-requests-2026-11-20-recording-export.md`）: 書き出しが速さ 1.0 でも約 0.07% 伸び（糸 (Bank Band) で 285.257 s／元 285.048 s・265 s で +245 ms）、録音の秒で踊る Shosa がずれた。
- （旧・2026-11-16）速さ: **楽譜に書いたテンポが全体の速さを決める**（オーナー決定 2026-11-16）＝録音は「対応する小節の、楽譜の長さ（書いたテンポ）÷ 録音の長さ」の逆数の速さで鳴る（`warpFit`。131 と書いた譜面に 131.8 の録音なら 131/131.8 倍・音高は保つ）。楽譜のテンポを書き換えれば録音の速さもついて来る。小節ごとの揺れは今までどおり録音に合わせる。その上に Practice の Tempo とパネルの Speed（連動オンなら音高の比）が掛かる＝楽譜も同じ速さ（`audioPlan(s, practice.speed × warpFit).rate` が両方の速さ）。
- 鳴っている途中の切り替え（トグル・Tempo・パネル）は、今の時刻を古い基準で楽譜の時刻へ戻し、新しい基準で写し直して続ける（`practiceChanged`・ループは周の中の位置）。
- 小節を置いていない録音・小節数が違う録音は録音だけが頭から鳴り、理由を言う（`audioAlone`）。録音が読み込み中なら楽譜だけ。
- 残る穴: ⑴ ~~歌い手の声（Cantoria の WAV）は楽譜の時刻のまま＝録音と一緒に鳴らすと声だけ揺れについて行かない~~（2026-11-20 に埋めた・§7）⑵ MIDI 出力のときは録音は鳴らない ⑶ 範囲が反復をまたいで 2 片になる選択（`spanPieces` が 2 つ以上）は、録音のループが最初の片の頭から周の長さだけ。

## 6. まだ決めていない細部

- Orecchiante が形式 1 に足した 2 項目（2026-11-16・REQUESTS 4）: ファイルの `tuning`（A440 からの整数セント −50〜49）＝録音パネルのセントの初期値に使える（テープの録音を A440 に戻す）／小節ごとの `beats`（拍の頭の秒・小節の等分）＝S5 の拍への吸い寄せに使える。どちらも未使用。
- 読み直し（Replace）は人が打った小節線を書き換える（Orecchiante の指摘 2026-11-16）。**オーナー決定（2026-11-16）: 単に上書きでよい**＝Orecchiante や録音が新しくなる場面は考えない→読み直しても最初と同じ小節線が出るだけで、人の修正が失敗していれば捨てても困らない。誤操作も、音源ファイルを指定するまで動かないので起きない。控え（E）・人の線を錨にした読み直し（D4 (3)）・Ctrl+Z で戻せる形は作らない。確認の文が手で打った小節の数を言うのは残す（`replaceQuestion`）。
- **オーナー決定（2026-11-16）: 既にある `.lys` は置き換えるか、横に書くか**＝耳で書き起こした後にこの機能に気づき、自分のコードと Orecchiante の読みを見比べる場面のため。確認に [Replace] [Write Beside]。横は `song (Orecchiante).lys`（あれば `(Orecchiante 2)`…・隣のファイルも空いている名前＝`besideChart`）。自分の譜面には触らない。人の譜面に 2 本目の chords を差し込む案と、小節数が合えば録音の位置も付ける案は採らなかった（小節の数え方が合う保証がない・作業が大きい）。

- キー操作（M・B・S はプレビューにフォーカスがあるときだけ）、拍への吸い寄せ（オフにできる）、ペダル。
- 隣のファイル（形式 2）の項目と、書き手の取り合い（Lily# はマーク・ループ、Orecchiante は読み直し）。人が小節を足し消しして小節数が合わないとき。
- 速度・音高・EQ の値をファイルに書くか、表示の状態にするか（Lily# が決めてよい）。

## 7. 書き出し（WAV・MP3・MP4）に録音を入れる（オーナー報告 2026-11-16・第1286 で実装）

オーナー決定（2026-11-16）: WAV／MP3 にも MP4 と同じく入れる・MP4 のコード名は全部の楽譜で光らせる。

- **時刻**: webview の `practiced()` と同じ＝`audioExportCore.ts` の `recordedExportPlan`。音符と拍を `timeWarp(beats, BarEnd, bars)` で録音の秒へ移し（`warpNotes`／`warpBeats`）、`audioPlan(sound, practice.speed).rate` を速さにして `exportPlan` に渡す（2026-11-20 から `warpFit` は掛けない＝§5 の速さ）。録音の秒 0 はリストの 0（Count-in の後＝`Lead`）。
- **（2026-11-20・Shosa の依頼 3）書き出しは速さ 100%・Count-in なしなら元の録音と同じ秒の上**。頭が 34 ms 遅れていた原因は 2 つ（Lab `sessions/p1339/align`、ヘッドレス Edge と ffmpeg で実測）: ⑴ 書き出しの MP3（lamejs）に LAME タグが無く、復号が 1105 標本（25.1 ms）遅れる → `audioRenderCore.withGaplessTag` が Info フレーム（遅れ 576・末尾の詰め物・CRC）を先頭に置く＝ffmpeg と Chromium の復号で 0 標本差・長さも入力と同じ。タグを読まない再生機では先頭に 26 ms の無音のフレームが 1 つ増える（LAME の普通の MP3 と同じ）。⑵ `AudioPlayer.render` のリミッター（DynamicsCompressor）の先読み 6 ms（44.1 kHz で 264 標本）→ 伸縮もパートの和も無い録音はリミッターを通さない。通すときはその分を頭から切る。録音の MP3 の復号は Chromium も遅れを除いている（ffmpeg と 0 標本差）。
- **（2026-11-20・Shosa の依頼 4）歌い手の声も録音の揺れに付いていく**（下の「残る穴」を埋めた）: 拡張は、録音が楽譜と鳴っているページ（`PracticeState.recording`）の声を頼むとき、楽譜の拍（`lilysharp/playback` の `soundingOnly`）と録音の小節から `timeWarp` を作り、音節の始めと終わりを録音の秒へ移してから Cantoria に渡す（`singerCore.voiceOnWarp`）。声の鍵が変わるので別の声として歌い直す。ページは声がどの warp で歌われたか（`audioCore.warpKey`）を持ち、今の warp と同じ声だけを鳴らす（違えば歌い直すまで楽器が代わる）。録音のオン・オフや小節線の移動は `practiceState` で拡張に届き、歌い直す。書き出し（`singJobs`）も、録音を入れる仕事では同じように移す。
- **配線**: webview は録音が楽譜と鳴る状態（オン・読み込み済み）のとき `practiceState.recording`（小節・`audioSound()`・フェーダー）を送る（`postPracticeState`・`showAudio` と読み込みの完了でも送る）。LSP の `PlaybackExport.BarEnd`。拡張の `practisedJobs` が `AudioPlay` を付け、歌い手の後の `recordJobs` がプレビューに `renderAudioAsHeard` を頼む → webview は `AudioPlayer.render`（同じエンジン・rate・shift・gain・リミッター、フェーダーは除く）を OfflineAudioContext で描き、10 秒ずつ `audioRendered` で返す → `AudioJob.Recording`（ステレオ）→ `renderAudioFiles` が `mixInStereo` で楽譜の音に足す（ゲインはフェーダー ÷ プレビューの master 0.9＝`PREVIEW_MASTER`、その後 `fileLevel`）。MP4 は `writeVideos` が同じ WAV を使い、長さは録音の終わりまで（`fileSeconds`）。プレビューが無い・描けないときは録音なしで書き、出力チャンネルに理由。
- ⚠️ **描画は復号したバッファ自身のレートで**: Signalsmith は入力を自分のコンテキストのレートの標本として読む＝48 kHz の録音を 44.1 kHz の OfflineAudioContext で描くと ×1.125 が ×1.034 になった（実物の VS Code で実測・Lab `p1286/e2e`）。書き出しが `mixInStereo` で再標本化する。
- **MP4 の映像の長さ**: concat の最後の 1 枚の長さを `-r` だけでは落としていた（曲で 0.47 s、録音が曲の後まで鳴ると 1.6 s 映像が先に終わる）＝`videoArgs` は `[0:v]fps=30` を通す。
- **確かめ方**: 網は `audioExportCore.test.ts`（時刻・Count-in・テンポ・小節なし）と `mixInStereo`／`fileSeconds`。実物の VS Code（CDP・簡易ダイアログ `files.simpleDialog.enable` を操作・Lab `p1286/e2e`）で WAV／MP3／MP4 を書き、録音のクリックが楽譜の小節頭（0.89／2.67／4.89／6.67／8.89 s＝秒 ÷1.125）に来ること・MP4 の映像と音が 12.4 s で揃うことを測った。⚠️ その計器は拡張の写し（`server` に自己完結の LSP を publish）で回す＝リポジトリの `editors/vscode/server` に自己完結版があると `lilysharp.developer.languageServer` より優先される。
- **（2026-11-26・オーナー決定）録音を音なしに**（`"silent": true`・`docs/accompaniment-design.md`）: 伴奏を Accept した曲は、録音を鳴らさずに小節だけを時計に使う（`audioSilent`・`audioTimesOnly`）。書き出しは録音の秒の上で録音を混ぜず、歌声も録音の小節で歌う。ミキサーの Recording の行は `(silent)` と出て、押すと鳴り、隣のファイルが `"silent"` を忘れる。
- **（2026-12-02・オーナー決定）録音をオフにしても小節は録音のまま**: 再生中にミキサーで録音をオフにすると、楽譜は自分のテンポに戻り、歌声をその秒で歌い直していた（オーナー「歌声を作り直してしまう」・Orecchiante の「カブトムシ」）。選択「録音のテンポのまま」＝隣に録音があり小節が置かれていれば、聞こえなくても小節は録音の秒（`audioTimesOnly` から `audioSilent` の条件を外した）。オン・オフはただの消音で、warp が変わらないので歌い直さない。書き出しも録音の小節の上で、録音は混ぜない（知らせの文は「not heard」）。
- **（同日・オーナーの依頼）Tempo のパネルの「Timing」**: 録音が 1 つも聞こえていないときの楽譜の時間を選ぶ＝`Recording`（録音の小節・既定）／`Score`（楽譜のテンポ）。隣に録音があり小節が置かれている楽譜だけに出る（`showTiming`）。録音が聞こえている間は Recording のまま灰色（楽譜と録音を一緒に鳴らすには録音に合わせるほかない）。Score を選ぶと歌声はその秒で歌い直す（ボタンの説明に書いた）。選んだものは録音ごとに覚える（`keepAudioSettings` の `timing`・既定でなければ）。案はオーナーが Tempo のパネル・ミキサーの Audio の頭・ヘッダーのテンポから選んだ。
- 残る穴: ~~歌い手の声は録音の揺れについて行かない（§5 の ⑴ と同じ）~~（2026-11-20 に埋めた・上）。プレビューを閉じた状態の Explorer の書き出しには録音は入らない（録音の状態はプレビューが持つ）。

同じ報告の ⑴ は閉じた: `ScoreVideo.HeadsByNote` が `notehead` に加えて `chordName` の箱も拾う（コード行の音の `S`／`O` はコード名の位置）。網 `ScoreVideoLightTests`。

## 8. 録音をパートごとにオン・オフ（Orecchiante REQUESTS 16・第1288）

オーナーの希望「レコーディングのオンオフをパートごとに行えるようにすべきだ。耳コピにとても便利だ」・「特定の楽器に寄せない」。Orecchiante 0.7.0 は変換のたびに録音を分けて書く: 隣のファイルの `parts` が `{"drums": "x.parts/drums.flac", "bass": …, "other": …, "vocals": …}`（順はこのまま・道は `audio` と同じ読み方）、各パートは FLAC・モノラル・16 bit・44.1 kHz・録音と同じ長さで録音の秒の上（Orecchiante SIDECAR.md）。Orecchiante は次に 6 パート（guitar・piano を足す htdemucs_6s）を予定。

**オーナー決定（2026-11-17・Claude の案を了承）**:
1. 全部オン（フェーダーも全部 100%）のときは**元の録音**を鳴らす（分離の誤差 32 dB を避ける）。1 本でもオフか 100% でないときは、残りのパートの和を鳴らす。
2. 伸縮の重さは実測して決める（下の「測ること」）。
3. 楽譜や隣のファイルが別のフォルダへ移る・コピーされるとき、`parts` の道も `audio` と同じ規則で書き直す（フォルダの中身は動かさない＝録音と同じ扱い）。
4. モノラルで足りる（全部オンのときは元の録音＝ステレオのまま）。
5. パートは `parts` に書かれた**数と順**で並べ、名前で決め打ちしない（4 でも 6 でも同じ道）。

**形**:
- 拡張: `parseSidecar` が `parts` を `{ name, file }[]`（書かれた順）で読む。`sendAudio` は録音の音を送った後に、各パートのファイルの中身を `audioParts` で送る（webview が自分で復号できる形式だけ・見つからないパートはその名前と理由）。送り直しの鍵にパートのファイルの stat も入れる。
- webview の再生（`AudioPlayer`）: パートを N チャンネルの 1 本の `AudioBuffer` にまとめる（チャンネル i がパート i）。鳴らすときは伸縮のノード 1 つに N チャンネルで渡し（Signalsmith の `outputChannelCount: [N]`）、出力を `ChannelSplitter` で分けてパートごとの `GainNode`（オフは 0・フェーダー 0〜2）を通し、録音の gain（リミッターの手前）で足す。連動オン（再標本化）も同じ N チャンネルのバッファを `AudioBufferSource` で鳴らして分ける。1 つのノードなので N 本の時刻は標本単位で揃う。パートのノードはパートを 1 本でもオフにしたときに初めて作る（使わなければメモリは増えない）。
- 元の録音とパートの切り替え（全部オン ⇄ どれかオフ）は、鳴っている位置から鳴らし直す（楽譜と一緒なら `practiceChanged`）。パートの間のオン・オフとフェーダーは、鳴らし直さずに gain を変えるだけ。
- UI: Practice の Parts の「Recording」の行の下に、パートごとの行（トグル＋フェーダー・字下げ）。録音パネルの一番上の Recording の行の下にも同じ行（2 か所は同じ値を見せる）。「Reset parts」はパートを全部オンに、「Reset faders」はパートのフェーダーも 100% に。パートの状態はページのもの（保存しない・Practice のパートと同じ）。
- 書き出し（§7）: `AudioPlayer.render` も今のパートの状態で描く（全部オンなら元の録音）。

**測ること**（オーナーの静かな窓をもらってから・Lab `p1288/parts/measure.mjs`）: ヘッドレス Edge で、30 秒を 0.8 倍で伸縮する時間（元の録音 2ch／パート 4ch を 1 ノード／6ch／両方／1ch のノード 4 つ）と、復号してノードに渡した後のプロセスのメモリ（5 分の曲で 1 パート約 53 MB の float、ノードが WASM の中へもう一度写す）。重すぎれば「和にしてから 1 ノード 1ch で伸縮」に替える（オン・オフとフェーダーは和を作る前に掛ける＝切り替えのたびに和を作り直す）。

**残る穴（作る前から分かっているもの）**: 録音が別のドライブで `audio` が絶対パスのまま変わらない移動では、`parts` の道は書き直されない（`audio` の書き直しに乗せているため）。

**実際の形（第1288）**: 上の形のまま。網は `audioCore.test.ts`「the recording's parts」（6 パート・順・壊れた項目・書き戻し・移動とコピー）。実物の VS Code（CDP・Lab `p1288/e2e/cdp-parts.mjs`・Orecchiante の作業場の My Life 284 秒＋4 パート）: パートは録音の約 1 秒後に読み込み済み（4 チャンネル・同じ長さ）／Practice と録音パネルに 4 行ずつ／書き出し用の描画の RMS（最初の 30 秒）＝全部オン（元の録音）0.1207・パートの和（フェーダー 1 本 99.9%）0.1202・bass だけ 0.0437・bass 以外 0.1096・全部オフ 0／鳴らしながら bass オフ＝元の録音の 2.29 秒からパートの 2.30 秒へ鳴らし直し・続けて drums オフ＝鳴らし直さない・全部オンに戻す＝元の録音へ同じ位置から。パネルが 60vh を越えて縦にスクロールし横のスクロールバーも出た＝`.practice-panel { scrollbar-gutter: stable }`。

**実測（2026-11-17・オーナーの静かな窓・Lab `p1288/parts/measure.mjs` → `result.json`・ヘッドレス Edge・48 kHz で復号）**:
- 重さ（30 秒を 0.8 倍で伸縮する時間）: 元の録音 2ch 529 ms（実時間の 1.8%）／パート 4ch を 1 ノード 965 ms（3.2%）／6ch 1391 ms（4.6%）／1ch のノード 4 つ 1218 ms（4.1%）。鳴るのは元の録音かパートの片方だけ＝1 コアの 5% 未満。1 ノードにまとめる方が軽い。
- メモリ（Edge のプロセスの private）: 起動 531 MB → 元の録音（モノラル）と 4 パートを復号 906 MB（+375）→ 伸縮のノードに渡す 1490 MB（+584）。5 分の曲の 1 パートは float で約 55 MB＝パートを使うと**復号した N チャンネルのバッファと伸縮の中の写しで約 440 MB**（6 パートで約 650 MB）。
- ⇒ **パートは最初に 1 本オフにしたとき初めて復号する**ように変えた（`ensureParts`）。それまでは FLAC のバイト（4 本で約 40 MB）だけ＝Orecchiante 0.7.0 の譜面（毎回パートつき）を開くだけで約 220 MB 払っていたのが無くなった。復号の間（約 1.4 秒）は元の録音が鳴り続け、終わったらその位置からパートへ（`onPartsDecoded` → `audioReplayIfSwitched`）＝待つ形では最初の 1 回に 2 秒の無音が出た（実物の VS Code で実測）。
- 残る重さ: パートを使っている間の約 440 MB（4 パート・5 分）。減らすなら ⑴ 伸縮の中の写しだけにして N チャンネルのバッファを捨てる（連動オンの再標本化はそのとき作り直す）⑵ パートを 16 bit で持ち、鳴らす直前に和を作って 1ch で伸縮（切り替えのたびに作り直し）。入れない（**オーナー決定 2026-11-17: 今のまま**＝使わない人には掛からないので、使ってみてから判断）。
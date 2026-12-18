# 二代配樂對照：開場 OP 與春季育成

同一首曲子的旋律，先聽原盤曲譜、再聽原版錄音，最後聽 A 音色的重演。**這頁只提供試聽工具和做法，不下載、也不收錄遊戲音樂。**

## 三種版本

| 試聽 | 開場 OP（第二段，先前 A/B 試聽用曲） | 春季育成 |
| --- | --- | --- |
| 原盤曲譜／原始取樣 | `Bgm/G32.wav` ※ 2:33.8 | `Bgm/G35.wav` ※ 1:48.6 |
| 原版 PCM 錄音 | `Bgm/G01.wav` 3:02.0 | `Bgm/G04.wav` 5:01.7 |
| MIDI A 重演 | `BgmProfiles/A/G01.mp3` 3:02.0 | `BgmProfiles/A/G04.mp3` 5:01.7 |

※ 黃金版這兩個檔名雖然是 `.wav`，內容是 DSM tracker 曲譜與取樣，不是標準 `.mid`，也不是 PCM 錄音。試聽工具用 libopenmpt 按曲譜和原始取樣渲染一輪，**不宣稱是舊 Windows 裡「MIDI」選項的逐位元錄音**。G04／G35 的春季對應依曲序辨識；已驗證檔案可試聽，尚未透過黃金版的五月育成畫面另行核對實際開檔。此處檔號不應套用到 Steam 或 DOS 版；[官方發行的原聲帶曲目表](https://store.steampowered.com/app/540000/?l=tchinese)可參考曲名，不是本光碟檔號來源。

## 怎麼聽主旋律

- **開場 OP**：先用 DSM 播完整一輪，記住起句、主題重現和尾句。切到 PCM 聽同一句在原版單聲道混音裡怎麼和伴奏疊在一起；再切 A，留意持續音的音色、伴奏位置與主旋律音頭。A 是從同一份曲譜換音色重演，不是從單聲道 PCM 分軌。
- **春季育成**：把 DSM 的第一輪用作辨認主題的基準。PCM 和 A 的檔案都約五分鐘，適合聽主題回來時的變化和收尾，不要因為播放時間不同就判定缺了一段旋律。A 會依照原 PCM 的時長重複／截取並做短淡出；它不是與 PCM 原錄音逐秒對齊。
- **先匹配音量再評音質**：這兩首的 A 版整段平均電平比原 PCM 約低 5–6 dB。可先把 PCM 音量降一些再切換。原版 PCM 是 22.05 kHz、8-bit 單聲道；A 是 44.1 kHz 雙聲道 320 kbps。差異主要來自曲譜如何播放、使用何種取樣與混音，而不是 MP3 碼率。較寬的左右聲道不代表多出原作音符。

## 用自己的光碟生成本機試聽頁

1. 用 v0.1.4-beta 一鍵工具從自己的兩張原版 ISO 建置，勾選「二代加製 MIDI A」。
2. 從 [libopenmpt 官方下載頁](https://lib.openmpt.org/libopenmpt/download/)下載 openmpt123 的 Windows 壓縮檔並解壓。以官方來源為限，選與電腦相符的 `openmpt123.exe`。此試聽已在 openmpt123 0.8.10 x64 驗證。
3. 保留此專案的 `tools/Compare-PM2-Audio.ps1` 與 `tools/PM2-Audio-Compare.html` 在同一資料夾。從專案根目錄在 PowerShell 執行（替換以下範例路徑）：

~~~powershell
& .\tools\Compare-PM2-Audio.ps1 -Game 'D:\PMC123-Portable\PM2WIN' -OpenMpt 'D:\工具\openmpt123.exe' -Output 'D:\PM2 本機試聽'
~~~

4. 在 Edge 開啟輸出資料夾內的 `Listen.html`。兩首各有三個可拖曳的完整音軌，切到另一首或另一音源時不會疊播。

實測六個檔案都能在 Edge 播放或跳播，網頁沒有發出 HTTP 請求。工具不修改遊戲、ISO 或存檔。音檔只留個人的本機試聽資料夾。

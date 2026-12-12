# 精訊《美少女夢工場 1–3 復刻版黃金合輯》XP 版｜Windows 11 隨身版建置工具

<img src="docs/media/pmc123-manual-cover.jpg" alt="精訊 Princess Maker 1.2.3 中文美少女夢工場原版手冊封面" width="280">

這個相容性專案適用於精訊發行的繁體中文雙片合輯。**使用前請自備這個版本的兩張正版光碟，或由原片製作的 ISO 備份。** 工具從你的媒體驗證並擷取遊戲資料，在本機產生可於 Windows 11 啟動的免掛載資料夾。已建置的資料夾可放到隨身碟。

## 辨識版本

| 光碟 | 內容 | 檔案總管卷標 |
| --- | --- | --- |
| DISC 1 | 《美少女夢工場》與《美少女夢工場 2》 | `PM1&2_v10` |
| DISC 2 | 《美少女夢工場～夢幻妖精～》 | `PM3xp_v.20` |

| DISC 1 | DISC 2 |
| --- | --- |
| <img src="docs/media/pmc123-disc-1.jpg" alt="合輯第一片原版光碟" width="270"> | <img src="docs/media/pmc123-disc-2.jpg" alt="合輯第二片原版光碟" width="225"> |

封面與片面為原版手冊及光碟實拍，供比對版本。

## 建置與遊玩

1. 到 [v0.1.1-beta](../../releases/tag/v0.1.1-beta) 下載 `PMC123-PortableBuilder-Beta.exe`，在 Windows 11 開啟。舊版建置器保留在 [v0.1.0-beta](../../releases/tag/v0.1.0-beta)。
2. 選取兩張 ISO 或光碟機代號，再選可寫入的輸出上層資料夾。只有一台光碟機時，先插入 DISC 1，兩欄選同一代號，等提示後換入 DISC 2。
3. 按「驗證並建置」。工具會建立 `PMC123-Portable`，並把驗證結果記錄在 `build-report.txt`。第一次可自動取得固定版本的 winevdm 和 DDrawCompat，也可將官方 ZIP 預先放在工具旁以便離線建置。
4. 建置完成後退出光碟或卸載 ISO。需要搬移時，複製整個 `PMC123-Portable` 資料夾。

| 版本 | 啟動方式 | 存檔位置 |
| --- | --- | --- |
| 一代 | `PM1\Start-PM1.exe` | `PM1\Save` |
| 二代 | `PM2WIN\Start-PM2.exe` | `PM2WIN` 內的 `.GNX` |
| 三代 | `PM3WIN\Start-PM3.exe` | `PM3WIN` 內的 `.SAV` |

三代預設播放原版廠商標誌與開場影片（影片約 2 分 49 秒），播完自動回到標題。`--intro` 仍可用；要直接進入標題，在 `PM3WIN` 開啟 PowerShell 後執行 `& .\Start-PM3.exe --skip-intro`。二代請從隨身版開啟 Start-PM2.exe，執行期間會借用本機資料的暫時磁碟代號，不需掛 ISO；請勿直接開啟原版 pm2win.exe。

## 本次更新與驗證

### 二代免掛載語音

建置器仍依光碟版檔案清單核對來源的 SHA-256，從自備的 DISC 1 擷取二代資料，包含 92 個 BGM 與 349 個語音檔。原版二代 EXE 與現有啟動器沿用上一版。Start-PM2.exe 以臨時磁碟代號指向已建置的本機 PM2WIN，將 WineVDM 所用的 CDROM 與 PATH 指向該根目錄，並在退出時解除映射。測試中的 Z: 是本機固定磁碟映射。

在 Windows 11 家用版 build 26300、無 CD-ROM 且未掛載 ISO 下，操作者實聽了「父女談話 → 最近情況」及一條原生大結局的女兒語音，兩處均未提示插入光碟。另確認遊戲執行期有 MCI 播放呼叫，本機結局 BGM 可讀。此次未抓到逐句語音檔名，也未逐一測試全部話題、結局或其他電腦。測試使用原版內建密技到達結局，乾淨產物的二代 EXE 與光碟原版雜湊相同。見[語音與結局驗證](docs/PM2-voice-and-ending-verification.md)。

### 三代原生開場

先前長時間黑畫面與退出卡住，曾定位到舊 MIDI 緩衝清理等待。本次保留既有的 MIDI 回呼相容修正。先後出現的原版廠商標誌及原 AVI 是開場流程的一部分，影片本身約 2 分 49 秒，仍使用光碟原版影音。

本次修改三代 Windows 啟動器、開發用 PowerShell 啟動腳本，以及建置進度與說明文字。無參數執行 Start-PM3.exe 時走完整開場。舊參數 **--intro** 仍可用，**--skip-intro** 可直接進標題。完整模式缺少影片時會明確提示。開發用腳本也支援 **-Intro** 和 **-SkipIntro**。

在 Windows 11 build 26300 的視窗模式，實測未掛載即可播放原 AVI，並自然進原生標題及開啟新遊戲。跳過模式也已到達標題和妖精對話。實體 4K 全螢幕、不同機器的解碼相容性及三代完整存讀檔仍待驗證。見[第三代開場與標題驗證](docs/PM3-original-intro-verification.md)。

### 乾淨建置、更新與回退

以更新後的程式碼開啟 PowerShell，在專案根目錄執行 **.\PortableBuilder\Build.ps1** 可編譯建置器。使用原本的兩片正版媒體或 ISO，輸出到新的空目錄，核對 build-report.txt 後依各代的 Start-PMx.exe 啟動。在本次測試中，從自備的兩份備份 ISO 重新建置，3,221 個檔案通過驗證。舊 DISC 1 的 PM1 音源只以同一正版媒體的正確檔案補入，雜湊必須符合。

從舊版更新時先保留整份舊的 PMC123-Portable，再把表列的各代存檔複製到新版對應位置。請在遊戲關閉時複製，並先備份同名檔案。要回退時，直接從保留的舊資料夾啟動；若要把新進度帶回，先再備份兩份存檔後才複製並測試讀取。

## 實測與限制

- **原片建置**：在 Windows 10 Pro 22H2（19045.6466）實機，以同一光碟機讀完兩片正版光碟。建置報告顯示 3,221 個檔案通過 SHA-256 驗證，毋須補檔。
- **Windows 11**：同一份隨身版從實體隨身碟開啟時，中文顯示正常。一、二代已實測遊玩與重開讀檔。一代曾偶發卡在音源選單。三代在 Windows 11 build 26300，未掛載光碟，已驗證原 AVI 含聲音自然播完並進入原版標題；完整存讀檔與實體 4K 全螢幕仍待測。
- **Windows 10**：實測一、二代可以啟動，但部分遊戲文字顯示亂碼。三代曾在相同環境顯示啟動錯誤。亂碼外觀符合以 CP932 解讀 Big5 的結果，舊電腦的有效字碼頁與三代錯誤原因仍待確認。

## 舊 ISO 與中文顯示

- 遇到一、二代的早期瑕疵 ISO，工具會嘗試讀取已知的磁區偏移。實測可驗證讀回 360 個必要輸出。舊映像中的 `PMWin\Snd\pm11.wav` 仍需用原片重新擷取，或依工具提示補入相同 SHA-256 的原版檔案。
- 整份隨身版可跨磁碟代號搬移。舊遊戲仍有 Big5 文字，Windows 的「非 Unicode 程式的語言」與中文顯示有關。若遇亂碼，可先查閱 [Microsoft 的系統語系說明](https://learn.microsoft.com/windows-hardware/customize/desktop/unattend/microsoft-windows-international-core-systemlocale)。

## 原始碼與回報

建置工具原始碼與進階用法見 [PortableBuilder](PortableBuilder/README.md)。光碟檢查與資料 ISO 匯出工具的原始碼也在此專案。

回報問題時請提供 Windows 版本、光碟卷標、是否從隨身碟執行、哪一代、重現步驟及錯誤文字。可附本機產生的 `build-report.txt` 或三代的 DDrawCompat 記錄。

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

1. 到 [Releases](../../releases/tag/v0.1.0-beta) 下載 `PMC123-PortableBuilder-Beta.exe`，在 Windows 11 開啟。
2. 選取兩張 ISO 或光碟機代號，再選可寫入的輸出上層資料夾。只有一台光碟機時，先插入 DISC 1，兩欄選同一代號，等提示後換入 DISC 2。
3. 按「驗證並建置」。工具會建立 `PMC123-Portable`，並把驗證結果記錄在 `build-report.txt`。第一次可自動取得固定版本的 winevdm 和 DDrawCompat，也可將官方 ZIP 預先放在工具旁以便離線建置。
4. 建置完成後退出光碟或卸載 ISO。需要搬移時，複製整個 `PMC123-Portable` 資料夾。

| 版本 | 啟動方式 | 存檔位置 |
| --- | --- | --- |
| 一代 | `PM1\Start-PM1.exe` | `PM1\Save` |
| 二代 | `PM2WIN\Start-PM2.exe` | `PM2WIN` 內的 `.GNX` |
| 三代 | `PM3WIN\Start-PM3.exe` | `PM3WIN` 內的 `.SAV` |

三代預設跳過兩段廠商標誌與開場 AVI。要看完整片頭，在 `PM3WIN` 開啟 PowerShell 後執行 `& .\Start-PM3.exe --intro`。二代在執行期間需要一個可用的暫時磁碟代號。

## 實測與限制

- **原片建置**：在 Windows 10 Pro 22H2（19045.6466）實機，以同一光碟機讀完兩片正版光碟。建置報告顯示 3,221 個檔案通過 SHA-256 驗證，毋須補檔。
- **Windows 11**：同一份隨身版從實體隨身碟開啟時，中文顯示正常。一、二代已實測遊玩與重開讀檔。一代曾偶發卡在音源選單。三代已驗證免掛載及快速進入標題流程，完整存讀檔與實體 4K 全螢幕仍待測。
- **Windows 10**：實測一、二代可以啟動，但部分遊戲文字顯示亂碼。三代曾在相同環境顯示啟動錯誤。亂碼外觀符合以 CP932 解讀 Big5 的結果，舊電腦的有效字碼頁與三代錯誤原因仍待確認。

## 舊 ISO 與中文顯示

- 遇到一、二代的早期瑕疵 ISO，工具會嘗試讀取已知的磁區偏移。實測可驗證讀回 360 個必要輸出。舊映像中的 `PMWin\Snd\pm11.wav` 仍需用原片重新擷取，或依工具提示補入相同 SHA-256 的原版檔案。
- 整份隨身版可跨磁碟代號搬移。舊遊戲仍有 Big5 文字，Windows 的「非 Unicode 程式的語言」與中文顯示有關。若遇亂碼，可先查閱 [Microsoft 的系統語系說明](https://learn.microsoft.com/windows-hardware/customize/desktop/unattend/microsoft-windows-international-core-systemlocale)。

## 原始碼與回報

建置工具原始碼與進階用法見 [PortableBuilder](PortableBuilder/README.md)。光碟檢查與資料 ISO 匯出工具的原始碼也在此專案。

回報問題時請提供 Windows 版本、光碟卷標、是否從隨身碟執行、哪一代、重現步驟及錯誤文字。可附本機產生的 `build-report.txt` 或三代的 DDrawCompat 記錄。

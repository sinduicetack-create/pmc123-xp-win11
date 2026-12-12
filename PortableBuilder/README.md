# PMC123 隨身版建置工具 Beta

適用於精訊《美少女夢工場 1–3 復刻版黃金合輯 XP》的兩張原版光碟或 Joliet 資料 ISO，卷標分別是 PM1&2_v10 與 PM3xp_v.20。

1. 雙擊 PMC123-PortableBuilder-Beta.exe，選取兩張 ISO 或光碟機代號和可寫入的輸出上層資料夾。只有一台光碟機時，先插入一、二代，兩欄選同一代號，依提示換入三代。
2. 按「驗證並建置」。工具會建立 PMC123-Portable，並將驗證結果寫在 build-report.txt。
3. 雙擊各代資料夾內的 Start-PM1.exe、Start-PM2.exe 或 Start-PM3.exe。三代預設播原版開場，原版影片約 2 分 49 秒，其前另有片頭標誌；也接受舊參數 `--intro`。若要直接進入標題，請用 `--skip-intro`。將整個資料夾複製到隨身碟即可搬移。

## 映像補救

一、二代舊映像有些資料位於目錄所記位置之後 288 個磁區。工具會在正常讀取失敗時嘗試該偏移，並檢查 SHA-256。Beta 已從舊映像驗證讀回 360 個必要輸出。

若仍有缺檔，從自己的原版光碟或可信備份取得檔案，按畫面列出的相對位置放到補檔資料夾。例如建立 Disc12\PMWin\Snd\pm11.wav，再把含 Disc12 的上層資料夾指定為補檔來源。三代補檔路徑以 Disc3 開頭。工具要求檔案大小及 SHA-256 都相符。原有 ISO 保持原樣。

## 相容元件

工具會下載並驗證下列版本。離線建置可將兩份官方原始 ZIP 放在 EXE 旁。

- winevdm 0.9.0 的 otvdm-v0.9.0.zip
  https://github.com/otya128/winevdm/releases/tag/v0.9.0
- DDrawCompat 0.7.2 的 DDrawCompat-v0.7.2.zip
  https://github.com/narzoul/DDrawCompat/releases/tag/v0.7.2

工具已在 Windows 11 x64 透過虛擬光碟機驗證同槽換片。Windows 7 SP1 搭配 .NET Framework 4.8 為實機測試目標。可分享建置工具給有正版媒體的玩家。輸出的遊戲資料請留作個人使用。

命令列也可使用 --build <一二代ISO> <三代ISO> <尚不存在的完整輸出資料夾> [補檔資料夾]。返回碼 0 為成功，1 為建置失敗，2 為參數格式不符。

## 從原始碼建置

在專案根目錄的 PowerShell 執行 `& .\PortableBuilder\Build.ps1`。編譯工具使用 Windows 上的 .NET Framework C# 編譯器，並在專案根目錄產生 `PMC123-PortableBuilder-Beta.exe`。

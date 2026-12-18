# PMC123 隨身版建置工具 Beta

適用於精訊《美少女夢工場 1–3 復刻版黃金合輯 XP》的兩張原版光碟或 Joliet 資料 ISO，卷標分別是 PM1&2_v10 與 PM3xp_v.20。

1. 雙擊 PMC123-PortableBuilder-Beta.exe，選取兩張 ISO 或光碟機代號和可寫入的輸出上層資料夾。只有一台光碟機時，先插入一、二代，兩欄選同一代號，依提示換入三代。
2. 若要本機生成二代 MIDI A 的 320 kbps MP3，勾選相應選項。按「驗證並建置」。工具會建立 PMC123-Portable，並將驗證結果寫在 build-report.txt。
3. 雙擊各代資料夾內的 Start-PM1-LargeWindow.exe、Start-PM2-LargeWindow.exe 或 Start-PM3-LargeWindow.exe（普通 Start-PM*.exe 仍保留）。三代預設播原版開場，原版影片約 2 分 49 秒，其前另有片頭標誌；也接受舊參數 `--intro`。若要直接進入標題，請用 `--skip-intro`。將整個資料夾複製到隨身碟即可搬移。

## 映像補救

一、二代舊映像有些資料位於目錄所記位置之後 288 個磁區。工具會在正常讀取失敗時嘗試該偏移，並檢查 SHA-256。Beta 已從舊映像驗證讀回 360 個必要輸出。

若仍有缺檔，從自己的原版光碟或可信備份取得檔案，按畫面列出的相對位置放到補檔資料夾。例如建立 Disc12\PMWin\Snd\pm11.wav，再把含 Disc12 的上層資料夾指定為補檔來源。三代補檔路徑以 Disc3 開頭。工具要求檔案大小及 SHA-256 都相符。原有 ISO 保持原樣。

## 相容元件

工具會下載並驗證下列版本。離線建置可將兩份官方原始 ZIP 放在 EXE 旁。

- winevdm 0.9.0 的 otvdm-v0.9.0.zip
  https://github.com/otya128/winevdm/releases/tag/v0.9.0
- DDrawCompat 0.7.2 的 DDrawCompat-v0.7.2.zip
  https://github.com/narzoul/DDrawCompat/releases/tag/v0.7.2

工具已在 Windows 11 x64 透過虛擬光碟機驗證同槽換片。大視窗和 MIDI 生成以 Windows 11 x64 為驗收目標；二代從本機遊戲資料夾讀取資料，不掛光碟。無可用短路徑時則建立臨時本機資料夾代號，正常退出後釋放。可分享建置工具給有正版媒體的玩家。輸出的遊戲資料請留作個人使用。

命令列也可使用 --build <一二代ISO> <三代ISO> <尚不存在的完整輸出資料夾> [補檔資料夾]。返回碼 0 為成功，1 為建置失敗，2 為參數格式不符。

另可用 `--build-midi` 取代 `--build` 生成二代 MIDI A。所需的固定版本套件、官方發布網址及 SHA-256 見 [packages.tsv](Audio/packages.tsv)。可預先放在 EXE 旁，或建置時下載並核對； MIDI 生成失敗但原版檔案通過檢查時，仍會產生可用 PCM 的輸出，請查看 `build-report.txt` 和建置提示，不單憑返回碼判定 MP3 已生成。

## 從原始碼建置

開發者需要 Windows 11 x64、Windows 內建的 .NET Framework C# 編譯器及 WinMetadata、Python 3 + `pefile`、Zig 0.15.2。玩家使用發行頁的已編譯工具時不需要這些開發工具。

```powershell
& .\PortableBuilder\Build.ps1 -Zig 'D:\工具\zig\zig.exe'
```

專案根目錄將產生 `PMC123-PortableBuilder-Beta.exe`。EXE 內嵌自有的啟動器、輸入相容 DLL、雜湊清單與說明，不內嵌遊戲執行檔、遊戲素材、存檔或 ISO，也不內嵌第三方相容套件。轉檔時驗證玩家提供的光碟資料及官方相容套件，再在新的隨身版資料夾生成相容程式。普通模式不受大視窗修改。更多使用方法與限制見[專案首頁](../README.md)。

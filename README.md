<div align="center">

# ✦ AGY Pulse

**Native Windows Glassmorphism Desktop Widget & Game-Bar Overlay untuk memantau penggunaan AI Google Antigravity (AGY) secara real-time.**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0ea5e9?style=flat-square&logo=windows)
![Binary Size](https://img.shields.io/badge/Single%20EXE-~195%20KB-818cf8?style=flat-square)
![Memory](https://img.shields.io/badge/RAM-~22%20MB%20(1%20Process)-34d399?style=flat-square)
![Dependencies](https://img.shields.io/badge/Dependencies-Zero%20Install-f59e0b?style=flat-square)
![License](https://img.shields.io/badge/License-MIT-64748b?style=flat-square)

<br/>

<img src="assets/preview.png" alt="AGY Pulse Glassmorphism Overlay Preview" width="380" />

</div>

---

## Kenapa AGY Pulse?

Dibangun **100% native C# WPF + DirectX + Win32 DWM Acrylic** — tanpa Electron, tanpa WebView2/Chromium, dan tanpa Python runtime.
- **Super Ringan:** Cuma **1 proses tunggal (`AGYPulse.exe`)** di Task Manager dengan **~27 MB Working Set RAM** dan **0% CPU** saat standby di background.
- **Real Glassmorphism:** Efek kaca buram **Windows 11 Acrylic** real-time di atas wallpaper/aplikasi, lengkap dengan 4 tema cahaya (`Cosmic`, `Violet`, `Emerald`, `Sakura`) dan slider opasitas kaca.
- **Instan ala Xbox Game Bar (`Win + G`):** Panggil dari aplikasi mana pun (VS Code, Browser, Antigravity, Desktop, Game) cukup tekan **`Win + J`**!
- **100% Lokal & Privat:** Membaca data lokal Google Antigravity (`%USERPROFILE%\.gemini\antigravity`) dalam mode **read-only**. Tidak mengirim data ke server mana pun.

---

## Fitur Utama

### 1. Live Google Antigravity (AGY) Telemetry — Token, Disk Writes & Disk Reads
- **3-Mode Switcher `[Token | Tulis | Baca]` di 4 Rentang Waktu (`5J`, `Hari`, `7H`, `All`):**
  - **Mode `Token`:** Total token diproses, token aktif (`Input + Output`), **Cache Hit Efficiency Ring**, jumlah `Turns`, `Tool Calls`, **Coding Streak**, dan grafik aktivitas per 30 menit / per jam / harian.
  - **Mode `Tulis` *(AGY Disk Writes)* & Mode `Baca` *(AGY Disk Reads)*:** Melacak seberapa banyak data yang ditulis & dibaca proses **Antigravity + Language Server** secara real-time (`GetProcessIoCounters` OS-level) per `5J`, `Hari Ini`, `7H`, dan `All` lengkap dengan grafik per jam, jumlah **`File Edit` / `File Baca`**, **`Write Ops` / `Read Ops`**, **`SSD +Δ`**, dan **SSD Health Ring** — tetap tercatat otomatis tiap 30 detik di background walau overlay sedang ditutup!
- **Distribusi Model AI & Badge Model Aktif:** Otomatis mendeteksi model yang dipakai (`Gemini 4 Neon`, `Gemini 4 Carbon`, `Gemini 4 Hydrogen`, `Gemini Flash`, `Claude`, dll.).
- **Tab `Sesi`:** Memantau sesi Antigravity terbaru lengkap dengan indikator **`LIVE`** saat agent sedang aktif berjalan.

### 2. Info Laptop & Quick Dock
- Jam & tanggal lokal real-time + sapaan personal (nama panggilan bisa diubah di **Setelan**).
- **System Vitals:** Baterai/Charging, **CPU %**, **RAM**, sisa storage drive lokal (otomatis mendeteksi drive di PC kamu + warna peringatan kalau sisa ruang menipis), **NVMe SSD Total Host Writes & Host Reads (GB/TB), Health %, Suhu °C, & Power-On Hours** *(dibaca langsung via Win32 SMART NVMe tanpa perlu Run as Administrator!)*, ringkasan **`AGY Hari Ini (W / R)`**, status internet, dan uptime.
- **Tab `Aksi`:** 1-klik buka **Antigravity**, buka folder **Data AGY**, **Export laporan JSON** ke Desktop (`agy-usage-report.json`), `Deep Sync`, plus **Catatan Cepat Desktop** (auto-save).

### 3. Overlay Shortcut (`Win + G` Style) & Desktop Ergonomics
- **3 Mode Layar:**
  - **`Overlay HUD` *(Default)*** — Sembunyi rapi di tray, langsung muncul di atas semua aplikasi saat tekan **`Win + J`**, lalu auto-tutup saat klik luar atau tekan `Esc`.
  - **`Desktop Home`** — Menempel rapi di layar desktop di belakang aplikasi (tetap tampil saat `Win + D`), dan bisa dipanggil sementara ke depan lewat **`Win + J`**.
  - **`Always Top`** — Menempel di paling depan layar.
- **Compact / Full HUD (`−` / `+`):** Lipat menjadi mini HUD bar super ringkas.
- **Auto-Start Windows:** Bisa diaktifkan 1-klik di **Setelan (`⚙`)**.

---

## Cara Pakai (Untuk Semua Pengguna Windows)

### Persyaratan
- **Windows 10 / Windows 11** (64-bit) — direkomendasikan Windows 11 untuk efek Acrylic & sudut membulat native terbaik.
- **Google Antigravity (AGY)** sudah terpasang & pernah digunakan di PC kamu (data dibaca otomatis dari `%USERPROFILE%\.gemini\antigravity`).

### Cara 1 — Langsung Pakai (Paling Cepat, Tanpa Install Apa Pun)
1. Klik tombol hijau **`Code` → `Download ZIP`** di halaman GitHub ini, lalu ekstrak ke folder pilihanmu (misal `D:\Apps\agy-pulse` atau `C:\Tools\agy-pulse`).
   > Atau clone via terminal:
   > ```bash
   > git clone https://github.com/ryuuuuuuiii/agy-pulse.git
   > ```
2. Klik dua kali **`AGYPulse.exe`**.
   - *(Opsional)* Jika Windows SmartScreen muncul peringatan publisher tak dikenal karena binary open-source belum di-sign, klik **`More info` → `Run anyway`** — atau compile sendiri dari source code menggunakan Cara 2 di bawah.
3. *(Opsional)* Jalankan **`Install_Desktop_Shortcut.bat`** untuk otomatis membuat shortcut **AGY Pulse** di Desktop.
4. Tekan **`Win + J`** kapan saja dari aplikasi mana pun untuk memunculkan/menutup overlay!

### Cara 2 — Build Sendiri dari Source Code (100% Transparan, Tanpa Install SDK)
Windows sudah memiliki compiler C# bawaan (`.NET Framework 4.x csc.exe`) dan `winsqlite3.dll`, jadi kamu **tidak perlu install Visual Studio, .NET SDK, Python, ataupun Node.js**:

```bash
git clone https://github.com/ryuuuuuuiii/agy-pulse.git
cd agy-pulse
build.bat
```
File **`AGYPulse.exe`** (~172 KB) akan langsung selesai dikompilasi dalam ~1 detik dan siap dijalankan.

---

## Panduan Kontrol & Shortcut

| Aksi | Cara / Shortcut |
| :--- | :--- |
| **Buka / Tutup Overlay dari mana saja** | **`Win + J`** *(default, bebas bentrok Windows)* |
| **Tutup Overlay cepat** | **`Esc`** atau **klik di luar panel** |
| **Geser posisi widget** | **Drag** pada area header paling atas *(posisi tersimpan otomatis)* |
| **Ganti Mode Layar** | Klik tombol **`⚡ HUD` / `⌂ Home` / `▲ Pin`** di header, atau klik kanan ikon di System Tray |
| **Lipat jadi Mini HUD** | Klik tombol **`−` / `+`** di header |
| **Ganti Shortcut / Tema / Opasitas / Nama** | Klik badge **`Win+J`** atau ikon **`⚙`** (Setelan) |
| **Menu System Tray** | Klik kanan ikon orbital **AGY Pulse** di pojok kanan bawah taskbar |

### 5 Pilihan Shortcut Bebas Bentrok (Bisa Ganti 1-Klik di Setelan)
- **`Win + J`** *(Default — 2 tombol cepat seperti `Win + G`)*
- **`Win + Shift + G`**
- **`Win + ~`** *(tombol sebelah kiri angka `1`, bawah `Esc`)*
- **`Win + Alt + A`**
- **`Ctrl + Alt + A`**

---

## Struktur Project

```text
agy-pulse/
├── AGYPulse.exe                 # Aplikasi native standalone siap pakai (~172 KB)
├── build.bat                    # Compile ulang AGYPulse.exe tanpa SDK tambahan
├── Install_Desktop_Shortcut.bat # Buat shortcut AGY Pulse di Desktop (1 klik)
├── assets/
│   ├── agy_pulse.ico            # Ikon aplikasi & System Tray
│   └── preview.png              # Screenshot tampilan HUD
└── native_src/
    ├── Program.cs               # Entry point & single-instance mutex
    ├── HudWindow.cs             # DirectX WPF Glassmorphism UI, grafik Token & Writes, & interaksi
    ├── AgyTelemetry.cs          # Parser incremental transcript.jsonl + winsqlite3.dll
    ├── WritesTracker.cs         # Pelacak AGY Process Disk Writes & NVMe SSD delta (persisten)
    ├── WinGlass.cs              # Win11 DWM Acrylic, RegisterHotKey, NVMe SMART, & System Monitor
    └── ConfigStore.cs           # Konfigurasi lokal (data/config.json) & palet tema
```

---

## Lisensi

Dirilis di bawah [MIT License](LICENSE). Silakan pakai, modifikasi, atau kembangkan sesukamu — jangan lupa kasih **Star ⭐** kalau berguna!

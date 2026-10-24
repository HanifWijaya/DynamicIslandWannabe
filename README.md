# Dynamic Island for Windows (Spotify Controller)

[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Platform Windows](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?logo=windows)](https://www.microsoft.com/windows)
[![License MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

Aplikasi desktop overlay ala **Dynamic Island** (iOS) untuk Windows 10 & 11 yang melayang di bagian tengah atas layar (*top-center*). Aplikasi ini terhubung secara native ke **Spotify Desktop** secara realtime untuk menampilkan informasi lagu, cover album, serta menyediakan kontrol interaktif playback (*Play/Pause*, *Next*, *Prev*, *Seek*, *Volume*) dengan animasi morphing yang mulus.

---

## 🌟 Fitur Utama

- 🎵 **Integrasi Native Spotify (Windows SMTC)**:
  - Menggunakan API bawaan `Windows.Media.Control`.
  - **Zero-Config**: Tidak perlu Spotify Developer API key, token, atau login akun.
- 🏝️ **3 Mode Adaptif (*Morphing States*)**:
  - **State 0 (Idle)**: Micro-pill saat tidak ada musik yang diputar.
  - **State 1 (Compact)**: Pill lonjong melayang menampilkan cover album, judul lagu & artis, serta animated sound wave.
  - **State 2 (Expanded)**: Panel kontrol membesar dengan animasi halus saat di-hover/diklik, menyediakan detail album art, judul lagu, dan kontrol penuh.
- 🎚️ **Interactive Seekbar (Scrubbing)**:
  - Klik atau geser slider progress bar untuk melompat (*seek*) langsung ke durasi lagu yang diinginkan.
- 🔊 **Volume Control via Mouse Wheel**:
  - Arahkan kursor ke island dan gulir (*scroll*) roda mouse untuk menaikkan/menurunkan volume suara.
- 🖱️ **Drag-to-Reposition & Snap Back**:
  - Bebas memindahkan posisi island ke mana saja dengan klik-dan-tahan (*drag & drop*).
  - Klik kanan -> pilih **"Reset to Top-Center"** untuk mengembalikan posisi ke tengah atas monitor.
- 📋 **Right-Click Context Menu**:
  - Akses cepat untuk membuka Spotify, mereset posisi, atau menutup aplikasi (*Exit*).
- 🎮 **Smart Fullscreen Auto-Hide**:
  - Otomatis menghilang (*fade out*) saat membuka game atau video fullscreen (misal tombol F11 pada browser/YouTube), dan muncul kembali saat keluar fullscreen.
- 🪟 **True Desktop Overlay**:
  - *Always on Top* dan tidak mengotori taskbar atau switcher Alt+Tab (`WS_EX_TOOLWINDOW`).
  - Klik di luar area island tembus (*click-through*) ke aplikasi/browser di belakangnya.
- ⚡ **Super Ringan**:
  - Menggunakan WPF .NET 8 murni, konsumsi memori hanya **~35–45 MB RAM**.

---

## 📋 Kebutuhan Sistem (Prerequisites)

- **Sistem Operasi**: Windows 10 (versi 19041 / 20H1 ke atas) atau Windows 11 (64-bit).
- **Aplikasi Musik**: [Spotify Desktop App](https://www.spotify.com/download/windows/) (berjalan di background).
- **Untuk Developer / Build dari Source**: [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (sudah mencakup runtime).

---

## 🚀 Panduan Instalasi & Menjalankan

### Cara 1: Menggunakan Executable Siap Pakai (Rekomendasi)
Jika Anda sudah mem-build atau mengunduh rilis standalone:
1. Pastikan aplikasi **Spotify Desktop** sedang terbuka dan memutar lagu.
2. Buka folder `dist/` dan jalankan:
   ```text
   DynamicIsland.exe
   ```

---

### Cara 2: Menjalankan Langsung via Source Code (Developer)
1. **Clone repository ini:**
   ```bash
   git clone https://github.com/username/test-dynamicisland.git
   cd test-dynamicisland
   ```

2. **Restore dan jalankan aplikasi:**
   ```powershell
   dotnet run --project src/DynamicIsland.csproj
   ```

---

## 🛠️ Build Standalone Release (.exe)

Untuk mengompilasi menjadi satu file `.exe` mandiri yang bisa dijalankan di komputer Windows mana saja tanpa perlu menginstal .NET SDK:

```powershell
dotnet publish src/DynamicIsland.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist
```

File executable akan tersedia di:
```text
dist/DynamicIsland.exe
```

---

## 🎮 Panduan Penggunaan & Kontrol

| Aksi | Fungsi |
| :--- | :--- |
| **Hover Kursor / Klik Island** | Membuka panel kontrol lengkap (*Expanded mode*). |
| **Kursor Menjauh (*Mouse Leave*)** | Mengembalikan island ke ukuran lonjong ringkas (*Compact mode*). |
| **Klik Tombol ⏮ / ⏯ / ⏭** | Memutar, menjeda, atau mengganti trek lagu Spotify. |
| **Klik / Geser Slider Progress** | Melompat (*seek*) ke bagian menit lagu yang dipilih. |
| **Scroll Wheel Mouse (Atas/Bawah)** | Mengatur volume suara sistem / Spotify. |
| **Klik & Tahan (Drag) Area Kosong** | Menggeser posisi island ke posisi layar yang Anda sukai. |
| **Klik Kanan Island** | Membuka menu context: *Open Spotify*, *Reset to Top-Center*, *Exit Dynamic Island*. |

---

## 🛑 Cara Menutup / Mematikan Aplikasi

1. **Klik kanan** pada island -> Pilih **"Exit Dynamic Island"**.
2. **Jika dijalankan via terminal**: Tekan kombinasi tombol `Ctrl + C`.
3. **Via Task Manager**: Cari proses `Dynamic Island` / `DynamicIsland.exe` lalu klik **End Task**.
4. **Via PowerShell / CMD**:
   ```powershell
   taskkill /IM DynamicIsland.exe /F
   ```

---

## 📁 Struktur Proyek

```text
├── DynamicIsland.sln          # Solution file .NET 8
├── README.md                  # Dokumentasi proyek
├── docs/
│   ├── PRD.md                 # Product Requirement Document
│   └── PLAN.md                # Rencana implementasi step-by-step
└── src/
    ├── App.xaml               # Inisialisasi resource & lifecycle
    ├── App.xaml.cs            # Entrypoint bootstrap
    ├── app.manifest           # PerMonitorV2 High-DPI Manifest
    ├── DynamicIsland.csproj   # Konfigurasi project & TFM Windows 10/11
    ├── MainWindow.xaml        # Desain visual UI glassmorphism
    ├── MainWindow.xaml.cs     # Logika animasi morphing & window events
    ├── Converters/            # Value Converters (Visibility, Null check)
    ├── Helpers/
    │   ├── WindowHelper.cs    # Win32 P/Invoke, Topmost, ToolWindow & Volume
    │   └── FullscreenDetector.cs # Deteksi fullscreen mode eksklusif
    ├── Models/
    │   ├── MediaTrackInfo.cs  # DTO metadata trek lagu Spotify
    │   └── IslandState.cs     # State enum (Idle, Compact, Expanded)
    ├── Services/
    │   ├── ISpotifyMediaService.cs
    │   └── SpotifyMediaService.cs # Integrasi Windows SMTC WinRT API
    ├── Styles/
    │   └── Icons.xaml         # Vector geometries (Spotify, Play, Pause, Next, Prev)
    └── ViewModels/
        ├── ViewModelBase.cs   # INotifyPropertyChanged Base
        ├── RelayCommand.cs    # ICommand implementation
        └── IslandViewModel.cs # MVVM state binder & Spotify controller
```

---

## 📄 Lisensi
Proyek ini dilisensikan di bawah lisensi [MIT License](LICENSE).

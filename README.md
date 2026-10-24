# Dynamic Island for Windows (Spotify Controller)

[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Platform Windows](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?logo=windows)](https://www.microsoft.com/windows)
[![License MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

Aplikasi desktop overlay ala **Dynamic Island** (iOS) untuk Windows 10 & 11 yang melayang di bagian tengah atas layar (*top-center*). Aplikasi ini terhubung secara native ke **Spotify Desktop** secara realtime untuk menampilkan informasi lagu, cover album dengan lekukan sudut tumpul halus, serta menyediakan kontrol interaktif playback (*Play/Pause*, *Next*, *Prev*, *Seek*, *Volume*) dengan animasi fluid spring physics.

---

## 📦 Apa Saja yang Perlu Diinstal Sebelum Memakai?

Sebelum bisa menjalankan Dynamic Island di komputer Anda, pastikan perangkat lunak berikut sudah terpasang:

### 1. Aplikasi Resmi Spotify Desktop (Wajib)
* **PENTING**: Anda harus menginstal aplikasi **Spotify Desktop Client**, **bukan** Spotify Web Player di browser (Chrome/Edge), karena Windows hanya menyediakan API sesi media lokal untuk aplikasi desktop.
* **Akun**: Akun **Spotify Free maupun Premium** sama-sama didukung!
* **Download**: [Unduh Spotify untuk Windows](https://www.spotify.com/download/windows/)
* **Persiapan**: Pasang Spotify, lakukan login ke akun Anda, dan coba putar minimal satu lagu untuk memastikan audio aktif.

### 2. .NET 8.0 SDK (Wajib jika ingin menjalankan/mengembangkan dari source code)
* Diperlukan untuk mengompilasi dan menjalankan kode sumber C# WPF.
* *(Catatan: Jika Anda hanya ingin memakai file `.exe` yang sudah jadi di folder `dist/` atau dari halaman GitHub Releases, Anda **tidak wajib** menginstal .NET SDK).*
* **Download**: [Unduh .NET 8.0 SDK (x64 Installer)](https://dotnet.microsoft.com/download/dotnet/8.0)
* **Cara Verifikasi**:
  Buka PowerShell atau Command Prompt baru, lalu ketik perintah:
  ```powershell
  dotnet --version
  ```
  Jika muncul angka versi seperti `8.0.xxx`, artinya .NET 8 SDK sudah siap digunakan.

### 3. Git for Windows (Opsional)
* Berguna untuk meng-clone repository ini langsung melalui terminal.
* **Download**: [Unduh Git for Windows](https://git-scm.com/download/win)
* *(Alternatif: Anda bisa langsung mengklik tombol hijau **Code** -> **Download ZIP** di halaman GitHub ini tanpa perlu memasang Git).*

---

## 🚀 Panduan Instalasi & Menjalankan dari Awal

Pilih salah satu cara di bawah ini yang sesuai dengan kebutuhan Anda:

### Cara 1: Menggunakan Executable Siap Pakai (Paling Cepat & Mudah)
Jika Anda hanya ingin memakai aplikasinya langsung tanpa koding:
1. Pastikan aplikasi **Spotify Desktop** sudah terbuka di komputer Anda dan sedang memutar lagu.
2. Buka folder `dist/` di dalam project ini (atau unduh dari tab **Releases**).
3. Klik ganda (*double-click*) file:
   ```text
   DynamicIsland.exe
   ```
4. Dynamic Island akan langsung muncul melayang di posisi tengah atas layar monitor Anda!

---

### Cara 2: Menjalankan dari Source Code (Developer Mode)
Jika Anda ingin melihat atau memodifikasi kodenya:

1. **Clone repository ini ke komputer Anda:**
   ```bash
   git clone https://github.com/username/test-dynamicisland.git
   cd test-dynamicisland
   ```
   *(Atau ekstrak file ZIP yang sudah Anda download, lalu buka terminal di dalam folder tersebut).*

2. **Pastikan Spotify Desktop sedang berjalan dan memutar lagu.**

3. **Jalankan aplikasi via terminal:**
   ```powershell
   dotnet run --project src/DynamicIsland.csproj
   ```
4. Aplikasi akan otomatis melakukan restore paket, kompilasi, dan langsung memunculkan Dynamic Island di layar atas.

---

## 🛠️ Cara Build Menjadi Satu File `.exe` Mandiri

Jika Anda telah melakukan perubahan kode dan ingin mengompilasi kembali aplikasi menjadi satu file `.exe` mandiri (*standalone single-file*):

```powershell
dotnet publish src/DynamicIsland.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist
```

File hasil kompilasi akan otomatis dibuat di folder:
```text
dist/DynamicIsland.exe
```
File ini bersifat portabel dan bisa langsung dipindahkan ke mana saja tanpa perlu setup apa pun lagi.

---

## 🎮 Panduan Penggunaan & Kontrol Interaktif

| Aksi / Gerakan | Respon Dynamic Island |
| :--- | :--- |
| **Arahkan Kursor (*Hover*) / Klik Island** | Membuka panel kontrol lengkap (*Expanded mode*) dengan animasi spring elastis. |
| **Kursor Menjauh (*Mouse Leave*)** | Menciutkan island kembali ke bentuk lonjong ringkas (*Compact mode*). |
| **Klik Tombol ⏮ / ⏯ / ⏭** | Memutar, menjeda, atau mengganti trek lagu Spotify secara realtime. |
| **Klik / Geser Slider Progress** | Melompat (*seek*) langsung ke menit/detik lagu yang Anda inginkan. |
| **Scroll Roda Mouse di Atas Island** | Mengatur volume suara Windows / Spotify (ke atas = naik, ke bawah = turun). |
| **Klik & Tahan (Drag) Area Kosong** | Memindahkan letak island ke posisi monitor yang Anda sukai. |
| **Klik Kanan pada Island** | Membuka context menu: *Open Spotify*, *Reset to Top-Center*, *Run on Startup*, dan *Exit*. |

---

## 🛑 Cara Menutup / Mematikan Aplikasi

Anda dapat mematikan aplikasi dengan salah satu cara berikut:

1. **Langsung dari Island**: Klik kanan pada island -> pilih **"Exit Dynamic Island"**.
2. **Jika dijalankan via Terminal**: Tekan kombinasi tombol keyboard:
   ```text
   Ctrl + C
   ```
3. **Lewat Command Line (Force Close)**:
   ```powershell
   taskkill /IM DynamicIsland.exe /F
   ```
4. **Lewat Task Manager**: Tekan `Ctrl + Shift + Esc`, cari **Dynamic Island**, lalu pilih **End Task**.

---

## ❓ FAQ & Troubleshooting

#### 1. Kenapa Dynamic Island menampilkan tulisan "Spotify Idle"?
* Pastikan aplikasi Spotify Desktop Anda sudah dibuka dan sedang memutar lagu.
* Jika Spotify baru dibuka setelah Dynamic Island aktif, tunggu sekitar 3 detik (aplikasi memiliki sistem *auto-reconnect* otomatis), atau klik kanan pada island -> pilih **Open Spotify**.

#### 2. Apakah saya wajib memiliki akun Spotify Premium?
* **TIDAK**. Baik akun Free maupun Premium didukung penuh karena integrasi ini menggunakan API Windows System Media Transport Controls (SMTC) lokal.

#### 3. Perintah `dotnet` tidak dikenali di terminal?
* Jika Anda baru saja menginstal .NET 8.0 SDK, pastikan untuk **menutup dan membuka ulang** jendela terminal/PowerShell Anda agar *environment variable* `PATH` diperbarui oleh Windows.

#### 4. Bagaimana jika saya menggunakan monitor ganda (*Multi-Monitor*)?
* Dynamic Island mendukung multi-monitor dan berbagai skala resolusi DPI (100%, 125%, 150%). Jika Anda menggeser island ke monitor kedua dan mengklik kanan -> **Reset to Top-Center**, island akan otomatis menempel tepat di bagian tengah-atas monitor tempat jendela tersebut berada.

---

## 📁 Struktur Direktori Proyek

```text
├── DynamicIsland.sln          # Solution file .NET 8
├── README.md                  # Panduan lengkap proyek
├── LICENSE                    # Lisensi open-source MIT
├── docs/
│   ├── PRD.md                 # Product Requirement Document
│   └── PLAN.md                # Rencana arsitektur & milestone
└── src/
    ├── App.xaml               # Inisialisasi resource aplikasi
    ├── App.xaml.cs            # Entrypoint bootstrap
    ├── app.manifest           # PerMonitorV2 High-DPI Manifest
    ├── DynamicIsland.csproj   # Konfigurasi target Windows 10/11
    ├── MainWindow.xaml        # Antarmuka visual Dynamic Island (XAML)
    ├── MainWindow.xaml.cs     # Logika animasi spring, drag, dan hover
    ├── Converters/            # Value Converters (Visibility, Null check)
    ├── Helpers/
    │   ├── WindowHelper.cs    # P/Invoke Win32, Multi-Monitor & Volume
    │   ├── StartupHelper.cs   # Windows Registry Autostart Manager
    │   ├── CornerRadiusAnimation.cs # Custom fluid corner morphing timeline
    │   └── FullscreenDetector.cs    # Deteksi otomatis mode fullscreen
    ├── Models/
    │   ├── MediaTrackInfo.cs  # DTO metadata trek lagu
    │   └── IslandState.cs     # State enum (Idle, Compact, Expanded)
    ├── Services/
    │   ├── ISpotifyMediaService.cs
    │   └── SpotifyMediaService.cs   # Integrasi Windows SMTC WinRT API
    ├── Styles/
    │   └── Icons.xaml         # Vektor grafis SVG (Spotify, Play, Pause, Next, Prev)
    └── ViewModels/
        ├── ViewModelBase.cs   # INotifyPropertyChanged Base
        ├── RelayCommand.cs    # ICommand implementation
        └── IslandViewModel.cs # MVVM state binding & playback controller
```

---

## 📄 Lisensi
Proyek ini dilisensikan di bawah [MIT License](LICENSE). Bebas digunakan, dimodifikasi, dan didistribusikan.

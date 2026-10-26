# Dynamic Island for Windows

[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Platform Windows](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?logo=windows)](https://www.microsoft.com/windows)
[![License MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

Aplikasi desktop overlay modern ala **Dynamic Island** (iOS) untuk Windows 10 & 11 yang melayang di bagian tengah atas layar monitor (*top-center*). Dilengkapi animasi *fluid spring physics*, integrasi pemutar media universal, lirik lagu *real-time*, Pomodoro *Focus Timer* canggih, bilah pengalih aktivitas *Home Dock Bar*, serta *System HUD* yang responsif dan hemat daya.

---

## ✨ Fitur Unggulan Terbaru

### 🎵 Universal Media Player & Soundwave
* **Dukungan Multi-Aplikasi Media**: Terhubung secara native melalui Windows SMTC ke **Spotify Desktop**, **Apple Music**, pemutar browser (**YouTube**, Netflix, SoundCloud di Chrome/Edge), serta pemutar video lokal (**VLC**).
* **Adaptif Badge & Artwork**: Menampilkan cover album berlekuk halus, nama artis & judul trek, serta badge ikon aplikasi sumber yang adaptif.
* **Kontrol Musik Lengkap**: Tombol *Play/Pause*, *Next*, *Prev*, *Smart Shuffle*, slider durasi *scrubbing*, dan visualisator *vector soundwave* yang berdenyut sesuai status musik.

### 🎤 Smart Karaoke Synced Lyrics
* **Sinkronisasi Lirik Realtime**: Mengambil lirik sinkron (.lrc) secara otomatis melalui NetEase / LRCLIB API.
* **Auto-Scrolling dengan Tipografi Coolvetica**: Baris aktif otomatis bergerak ke tengah dengan highlight halus dan mask gradien atas-bawah tanpa potongan tajam.
* **Click-to-Seek**: Klik baris lirik mana pun untuk langsung melompat (*seek*) ke detik lagu tersebut.

### ⏱️ Focus Timer & Pomodoro Suite
* **Cincin Progres Melingkar Dinamis (*Dynamic Baseline Arc*)**: Busur lingkaran timer selalu dimulai dari **100% penuh** untuk durasi waktu apa pun yang Anda atur (misal 30 detik, 1 menit, 15 menit, atau 25 menit) dan berkurang searah jarum jam hingga habis.
* **Pengaturan Durasi Kustom (Menit & Detik)**:
  - Tombol penyesuai cepat detik: `[-1m] [-15s] [ ▶/⏸ ] [+15s] [+1m]`.
  - Preset instan: `[ 30s ] [ 5m ] [ 25m ] [ 45m ] [ ⚙ Atur ]`.
  - **Drawer / Editor Kustom**: Klik tombol `⚙ Atur` atau klik langsung angka jam raksasa untuk membuka pengatur stepper Menit & Detik (`Min [-] 00 [+] : Sec [-] 30 [+]`).
  - Menu klik kanan pada angka timer untuk penambahan/pengurangan waktu instan.
* **Animasi Alert "Time's Up!" Sinematik**:
  - Getaran *haptic tremor* halus pada sumbu X dan efek pernapasan *breathing pulse* pada skala pulau.
  - Border pulau berkedip dengan pendaran oranye Pomodoro.
  - Logo cincin dan angka detik otomatis disembunyikan, menyisakan teks tebal **"Time's up!"** di tengah pulau.
  - Klik pulau atau tombol mana pun untuk langsung memberhentikan getaran.
* **Pergerakan Tenang & Stabil**: Bebas getaran/pantulan pegas saat Anda menambah atau mengurangi waktu.
* **Dual Capsule Mode (Idle)**: Menampilkan jam digital dan timer berdampingan secara minimalis (`14:30 | 00:30`) saat idle.

### 🏠 Floating Home Dock Bar & Launcher Tray (Activity Switcher)
* **Floating Home Dock Bar**: Bilah navigasi mengambang kapsul (`[ 🏠  🎵  ⏱ ]`) yang otomatis muncul di bawah pulau saat mode expand maupun saat **di-hover pada mode Idle**.
* **Launcher Tray (App Hub)**: Panel peluncur aktivitas bergaya ubin (*app tiles*) untuk beralih instan antara Media Player, Focus Timer, dan Settings.

### 🔊 Dynamic System HUD (Volume & Brightness)
* **Volume Scroll & Feedback**: Putar roda mouse di atas pulau untuk menaikkan/menurunkan volume Windows dengan umpan balik visual instan (ikon speaker cerdas *mute / low / medium / high* dan bar persentase).
* **Brightness HUD**: Slider visual otomatis saat mengatur kecerahan layar monitor.

### 🎨 Glassmorphism & Visual Theme Engine
* **Dynamic Desktop Glass Frost**: Menggunakan sampling blur wallpaper Windows asli untuk efek kaca buram transparan semi-tembus pandang.
* **Pilihan Tema Siap Pakai**:
  - *Dark Obsidian* (Default Apple aesthetic)
  - *Apple Light Mode* (Putih mutiara semi-transparan dengan aksen charcoal)
  - *Frosted Glass / Aero* (Kaca transparan dengan border kristal)
  - *Pure OLED Black* (Hitam pekat 100% tanpa border untuk layar OLED)

### 🔔 Windows Notification Banner (Fase 3)
* **Animasi Morphing Banner (`360 x 58 px`)**: Pulau bertransformasi secara mulus saat notifikasi Windows masuk, menampilkan lencana ikon aplikasi, nama pengirim, dan pratinjau isi pesan.
* **Branding Aplikasi Adaptif**: Mengenali Discord, WhatsApp, Telegram, Kalender, Email, dan Sistem Windows dengan warna aksen khas serta ikon vektor khusus.
* **Interaksi Pintar**:
  - Auto-dismiss otomatis dalam **4.5 detik**.
  - **Hover Pause**: Timer auto-dismiss otomatis berhenti sementara saat kursor mouse berada di atas banner.
  - Tombol tutup cepat (`✕`) atau klik langsung pada banner untuk menutup notifikasi seketika.
  - Tombol **"Test Banner ✨"** di menu Settings untuk menguji coba tampilan dan animasi kapan saja.

### 🧭 Custom Idle Widget Selector (Fase 3)
* **Kustomisasi Widget Standby**: Pilih widget yang aktif saat pulau sedang idle melalui menu Settings:
  - 🕒 **Jam Digital**: Tampilan jam minimalis (format 12-jam atau 24-jam).
  - ⚡ **Beban CPU & RAM**: Monitor penggunaan prosesor dan memori secara langsung dengan P/Invoke Win32 kernel (< 0.001ms overhead, zero allocation).
  - ⛅ **Cuaca & Temperatur**: Menampilkan kondisi cuaca dan suhu lokal dari Open-Meteo dengan IP geolocation dan smart cache 30 menit.
  - 📅 **Kalender & Hari**: Menampilkan hari dan tanggal lengkap (misal: *Sen, 26 Okt*).
* **Terintegrasi Penuh dengan Dual Capsule Mode**: Teks widget yang dipilih otomatis muncul di slot kiri kapsul ganda saat timer atau stopwatch aktif (misal `⚡ 18% | 24:15` atau `⛅ 28°C | 24:15`).

### ⚡ Eco Mode & Low Memory Engine
* **Super Hemat RAM**: Mengonsumsi memori < 20 MB pada mode normal dan **< 5 MB** pada *Low Memory Mode*.
* **Manajemen Sumber Daya Pintar**: Pemangkasan *working set* agresif saat idle dan *throttling* otomatis saat layar monitor mati atau aplikasi fullscreen berjalan.

---

## 📦 Prasyarat Sistem

1. **Sistem Operasi**: Windows 10 (versi 1903+) atau Windows 11 (64-bit).
2. **Pemutar Media**: Spotify Desktop (Free/Premium), Apple Music, atau browser (Chrome/Edge).
3. **.NET 8.0 SDK / Runtime**: Diperlukan jika Anda menjalankan dari source code ([Unduh .NET 8.0](https://dotnet.microsoft.com/download/dotnet/8.0)). *(Tidak wajib jika menggunakan file `.exe` mandiri).*

---

## 🚀 Panduan Menjalankan Aplikasi

### Cara 1: Menjalankan dari Source Code (Developer)
```powershell
# 1. Clone repository
git clone https://github.com/username/test-dynamicisland.git
cd test-dynamicisland

# 2. Build dan jalankan aplikasi
dotnet run --project src/DynamicIsland.csproj
```

### Cara 2: Menjalankan Executable Standalone
Unduh file `DynamicIsland.exe` dari folder `dist/` atau tab **Releases**, lalu klik ganda untuk langsung menggunakannya tanpa instalasi runtime.

---

## 🎮 Panduan Kontrol & Gerakan Interaktif

| Aksi / Interaksi | Fungsi / Respon Dynamic Island |
| :--- | :--- |
| **Hover / Arahkan Mouse ke Island** | Membuka panel kontrol lengkap (*Expanded Mode*) atau memunculkan *Home Dock Bar* saat mode Idle. |
| **Kursor Menjauh (*Mouse Leave*)** | Menciutkan island kembali secara otomatis ke bentuk kapsul ringkas (*Compact / Idle*). |
| **Klik Tombol Home Dock Bar (`🏠 / 🎵 / ⏱`)** | Beralih instan antara Launcher Tray, Media Player, dan Focus Timer. |
| **Putar Roda Mouse (*Scroll Wheel*) di Island** | Mengatur volume audio Windows secara halus disertai System HUD. |
| **Klik / Geser Slider Musik** | Melompat (*seek*) ke menit/detik lagu yang diinginkan. |
| **Klik Baris Lirik Lagu** | Langsung memutar lagu dari lirik yang Anda klik (*Smart Karaoke Seek*). |
| **Klik Tombol `+15s` / `-15s` / `+1m` / `-1m`** | Menambah atau mengurangi durasi timer dengan tenang tanpa guncangan. |
| **Klik Angka Jam Besar / Tombol `⚙ Atur`** | Membuka drawer custom waktu untuk mengatur menit dan detik secara presisi. |
| **Klik Island saat "Time's up!"** | Langsung memberhentikan alarm getar dan mengembalikan status timer. |
| **Klik & Drag Area Kosong** | Menggeser posisi Dynamic Island ke mana pun di layar monitor Anda. |
| **Klik Kanan pada Island / Angka Timer** | Membuka menu konteks untuk opsi pengaturan cepat, tema, atau menutup aplikasi. |

---

## ⚙️ Panel Pengaturan (Settings Window)

Akses menu pengaturan lewat klik kanan pulau -> **Settings** atau tombol gir di Launcher Tray:
- **Mode Overlay**: *All Applications*, *Whitelist*, atau *Blacklist*.
- **Auto-Fade on Fullscreen**: Menyembunyikan island secara otomatis saat bermain game layar penuh atau menonton video F11.
- **Theme Selector**: Ganti tema visual (*Dark Obsidian, Apple Light, Frosted Glass, OLED Black*) secara instan.
- **24-Hour Clock Toggle**: Beralih antara format jam 24 jam dan 12 jam (AM/PM).
- **Dual Activity Toggle**: Mengaktifkan tampilan ganda jam dan timer di mode idle.
- **Low Memory / Eco Mode**: Mematikan efek visual berat untuk komputer berspesifikasi rendah (< 5 MB RAM).
- **Lock Position**: Mengunci posisi pulau agar tidak tergeser secara tidak sengaja.

---

## 📁 Struktur Direktori Proyek

```text
├── DynamicIsland.sln          # Solution file .NET 8
├── README.md                  # Panduan lengkap & dokumentasi fitur
├── LICENSE                    # Lisensi open-source MIT
├── docs/
│   ├── PRD.md                 # Product Requirement Document
│   ├── ROADMAP.md             # Peta jalan pengembangan fitur
│   └── pics/                  # Referensi desain & mockup antarmuka
└── src/
    ├── App.xaml               # Inisialisasi resource & style aplikasi
    ├── App.xaml.cs            # Entrypoint bootstrap & unit tests harness
    ├── MainWindow.xaml        # Antarmuka visual Dynamic Island (XAML)
    ├── MainWindow.xaml.cs     # Logika animasi spring, getar haptic, dan navigasi
    ├── Converters/            # Value Converters (Visibility, Theme, Null check)
    ├── Helpers/               # Helper Win32, Registry autostart, Fullscreen & Memory
    ├── Models/                # Data model & state (Media, Lyrics, Timer, Settings)
    ├── Services/
    │   ├── SpotifyMediaService.cs  # Integrasi GSMTC Windows Media
    │   ├── LyricsService.cs        # Sinkronisasi lirik LRC NetEase & LRCLIB
    │   ├── FocusTimerService.cs    # Mesin Pomodoro Timer & Stopwatch
    │   ├── SystemHudService.cs     # Pemantau volume dan kecerahan sistem
    │   ├── SettingsService.cs      # Penyimpanan konfigurasi JSON pengguna
    │   └── TrayIconService.cs      # Ikon notifikasi taskbar tray
    ├── Styles/                # ResourceDictionary tema & vektor SVG ikon
    ├── ViewModels/
    │   ├── IslandViewModel.cs      # ViewModel utama pengatur aktivitas
    │   └── SettingsViewModel.cs    # ViewModel pengatur preferensi aplikasi
    └── Views/
        └── SettingsWindow.xaml     # Antarmuka jendela pengaturan
```

---

## 📄 Lisensi
Proyek ini dilisensikan di bawah [MIT License](LICENSE). Bebas digunakan, dimodifikasi, dan didistribusikan.

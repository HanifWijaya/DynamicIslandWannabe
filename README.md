# Dynamic Island for Windows (v1.0.0)

[![Release v1.0.0](https://img.shields.io/badge/Release-v1.0.0-0078D6?logo=github)](https://github.com/HanifWijaya/DynamicIslandWannabe/releases)
[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Platform Windows](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(x64)-0078D6?logo=windows)](https://www.microsoft.com/windows)
[![License MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![Memory](https://img.shields.io/badge/Memory-%3C%2020%20MB%20(Normal)%20%7C%20%3C%205%20MB%20(Eco)-30D158)](README.md#-eco-mode--performa-ekstrem)

Aplikasi desktop overlay modern ala **Dynamic Island (iOS)** untuk Windows 10 & 11 (64-bit) yang melayang secara elegan di bagian tengah atas layar monitor (*top-center*).

Dilengkapi animasi *fluid spring physics*, pemutar media universal dengan kontrol volume terintegrasi, lirik karaoke sinkron *real-time*, suite Pomodoro & Stopwatch, bilah pengalih aktivitas *Home Dock Bar*, banner notifikasi sistem cerdas, serta widget standby yang sangat responsif dan hemat daya (< 20 MB RAM).

---

## ⚡ Download Versi Rilis (Siap Pakai)

Anda dapat langsung mengunduh dan menjalankan aplikasi tanpa perlu instalasi atau setup runtime:

👉 **[Unduh DynamicIsland.exe (Single-File Standalone)](https://github.com/HanifWijaya/DynamicIslandWannabe/releases/latest)**

* **Portable**: Cukup unduh satu file `.exe` dan klik ganda untuk menjalankannya.
* **Self-Contained**: Semua runtime .NET 8 dan library dependensi sudah terbungkus rapi di dalam satu file executable.
* **Zero Bloat**: Bebas iklan, bebas telemetri, dan resource bahasa non-Inggris/Indonesia telah dibersihkan.

---

## ✨ Fitur Unggulan

### 🎵 1. Universal Media Player & Audio Engine
* **Dukungan Multi-Aplikasi**: Terhubung secara native via Windows GSMTC ke **Spotify Desktop**, **Apple Music**, pemutar browser (**YouTube**, Netflix, SoundCloud di Chrome/Edge/Firefox), serta pemutar lokal (**VLC**, Windows Media Player).
* **Artwork & Badge Adaptif**: Menampilkan cover album berlekuk halus (*smooth blunt corners*), judul trek & artis, serta badge logo pemutar media yang adaptif.
* **Kontrol Musik Lengkap**: Tombol *Play/Pause*, *Next*, *Previous*, *Smart Shuffle*, slider durasi *scrubbing* presisi tanpa celah subpixel, dan *vector soundwave* yang berdenyut sesuai irama musik.
* **iOS Control Center Volume Slider**: Slider volume terintegrasi di mode *Expanded* dengan ikon speaker dinamis (*mute / low / medium / high*) dan tombol mute instan.

### 🎤 2. Smart Karaoke Synced Lyrics
* **Sinkronisasi Lirik Realtime**: Mengambil lirik sinkron (.lrc) secara otomatis melalui NetEase & LRCLIB API.
* **Auto-Scrolling dengan Tipografi Coolvetica**: Baris lagu aktif otomatis bergerak ke tengah layar dengan highlight halus dan mask gradien atas-bawah tanpa potongan tajam.
* **Click-to-Seek**: Klik pada baris lirik mana pun untuk langsung melompat (*seek*) ke detik lagu tersebut.

### ⏱️ 3. Pomodoro Focus Timer & Stopwatch Suite
* **Cincin Progres Melingkar Dinamis (*Dynamic Circular Baseline*)**: Busur lingkaran timer selalu dimulai dari **100% penuh** untuk durasi berapa pun (misal 30 detik, 1 menit, 15 menit, atau 25 menit) dan berkurang searah jarum jam hingga waktu habis.
* **Pengaturan Durasi Cepat & Fleksibel**:
  - Tombol penyesuai cepat detik: `[-1m] [-15s] [ ▶/⏸ ] [+15s] [+1m]`.
  - Preset instan: `[ 30s ] [ 5m ] [ 25m ] [ 45m ] [ ⚙ Atur ]`.
  - **Drawer Stepper Menit & Detik**: Klik tombol `⚙ Atur` atau klik angka jam besar untuk membuka pengatur stepper Menit & Detik secara presisi.
  - **Stopwatch Terintegrasi**: Mode stopwatch untuk menghitung waktu maju (*count-up*) secara realtime.
* **Animasi Alert "Time's Up!" Sinematik**:
  - Getaran *haptic tremor* halus pada sumbu X dan efek pernapasan *breathing pulse* pada skala pulau saat waktu habis.
  - Border pulau berkedip dengan pendaran oranye Pomodoro dan teks tebal **"Time's up!"**.
  - Klik pulau atau tombol mana pun untuk mematikan alert getar seketika.
* **Dual Capsule Mode**: Menampilkan jam digital/widget dan timer berdampingan secara minimalis (`14:30 | 00:30`) saat idle.

### 🏠 4. Floating Home Dock Bar & Launcher Tray
* **Floating Home Dock Bar**: Bilah navigasi kapsul mengambang (`[ 🏠  🕒  🎵  ⏱ ]`) yang otomatis muncul di bawah pulau saat mode *Expanded* maupun saat pulau di-hover pada mode *Standby*.
* **Launcher Tray (Activity Switcher)**: Panel peluncur aktivitas bergaya ubin (*app tiles*) ala iOS untuk beralih instan antara **Standby Mode**, **Now Playing**, **Pomodoro Focus Timer**, dan **Settings**.

### 🔔 5. Windows Notification Banner
* **Animasi Morphing Banner (`360 x 58 px`)**: Pulau bertransformasi secara mulus saat notifikasi Windows masuk, menampilkan lencana ikon aplikasi, nama pengirim, dan pratinjau isi pesan.
* **Branding Aplikasi Adaptif**: Mengenali Discord, WhatsApp, Telegram, Kalender, Email, dan Sistem Windows dengan warna aksen khas serta ikon vektor khusus.
* **Interaksi Notifikasi**:
  - Auto-dismiss otomatis dalam **4.5 detik**.
  - **Hover Pause**: Timer auto-dismiss otomatis berhenti sementara saat kursor mouse berada di atas banner.
  - Tombol tutup cepat (`✕`) atau klik langsung pada banner untuk menutup notifikasi seketika.
  - Tombol **"Test Banner ✨"** di menu Settings untuk menguji coba animasi kapan saja.

### 🧭 6. Contextual Standby Widgets
Kustomisasi tampilan pulau saat sedang *Standby / Idle* melalui menu Settings:
* 🕒 **Jam Digital**: Tampilan jam minimalis (format 12-jam AM/PM atau 24-jam).
* ⚡ **Beban CPU & RAM**: Monitor penggunaan prosesor dan memori secara langsung dengan Win32 kernel P/Invoke (< 0.001ms overhead, zero allocation).
* ⛅ **Cuaca & Temperatur**: Kondisi cuaca dan suhu lokal realtime dari Open-Meteo dengan IP geolocation dan smart cache.
* 📅 **Kalender & Hari**: Menampilkan hari dan tanggal lengkap (misal: *Sel, 27 Okt*).

### 📌 7. Lock Expanded & Lock Position
* **📌 Lock Expanded View**: Kunci panel kontrol pulau agar tetap terbuka lebar meskipun mouse dijauhkan.
* **🔒 Lock Position**: Kunci posisi pulau agar tidak tergeser secara tidak sengaja saat menggunakan mouse.

### 🎨 8. Glassmorphism & Visual Theme Engine
* **Dynamic Desktop Glass Frost**: Menggunakan sampling backbuffer desktop Windows asli untuk efek kaca buram transparan (*frosted glass*).
* **4 Pilihan Tema**:
  1. **Dark Obsidian** (Aksen gelap khas Apple)
  2. **Apple Light Mode** (Putih mutiara semi-transparan dengan aksen charcoal)
  3. **Dark Frosted Glass** (Kaca buram gelap dengan rim kristal dan blur halus)
  4. **White Frosted Glass / Frosted White** (Kaca kristal es putih dengan efek frosted mist)

### 🍃 9. Eco Mode & Performa Ekstrem
* **Konsumsi Memori Sangat Rendah**: < 20 MB pada mode normal dan **< 5 MB** pada *Low Memory Mode*.
* **Manajemen Sumber Daya Pintar**: Pemangkasan *working set* agresif saat idle dan *throttling* otomatis saat layar monitor mati atau aplikasi fullscreen berjalan.

### 📂 10. File Shelf & Drag-and-Drop Tray
* **Tempat Penampungan File Sementara (*File Shelf*)**: Seret (*drag & drop*) file dari File Explorer ke Dynamic Island untuk menyimpannya sementara di rak pulau.
* **Drag-out Langsung**: Seret file dari shelf langsung ke aplikasi lain (email, chat, browser, folder lain).
* **Indikator & Kontrol**: Menampilkan jumlah file yang tersimpan, tombol buka/tutup cepat (`✕`), dan pembersihan rak instan.

---

## 🎮 Panduan Kontrol & Gestur Interaktif

| Aksi / Interaksi | Fungsi / Respon Dynamic Island |
| :--- | :--- |
| **Hover / Arahkan Mouse ke Island** | Membuka panel kontrol lengkap (*Expanded Mode*) atau memunculkan Quick Hub saat mode Standby. |
| **Kursor Menjauh (*Mouse Leave*)** | Menciutkan island kembali secara otomatis ke bentuk kapsul ringkas (*Compact / Idle*). |
| **Klik Tombol Home Dock (`🏠 / 🕒 / 🎵 / ⏱`)** | Beralih instan antara Launcher Tray, Standby, Media Player, dan Focus Timer. |
| **Putar Roda Mouse (*Scroll Wheel*) di Island** | Mengatur volume audio Windows secara halus disertai System HUD. |
| **Klik / Geser Slider Musik** | Melompat (*seek*) ke menit/detik lagu yang diinginkan. |
| **Klik Baris Lirik Lagu** | Langsung memutar lagu dari lirik yang diklik (*Smart Karaoke Seek*). |
| **Klik Tombol `+15s` / `-15s` / `+1m` / `-1m`** | Menambah atau mengurangi durasi timer dengan tenang tanpa guncangan. |
| **Klik Angka Jam Besar / Tombol `⚙ Atur`** | Membuka drawer custom waktu untuk mengatur menit dan detik secara presisi. |
| **Klik Island saat "Time's up!"** | Langsung memberhentikan alarm getar dan mengembalikan status timer. |
| **Drag & Drop File ke Island** | Membuka File Shelf dan menampung file sementara untuk dibagikan. |
| **Klik & Drag Area Kosong** | Menggeser posisi Dynamic Island ke mana pun di layar monitor Anda. |
| **Klik Kanan pada Island / Angka Timer** | Membuka menu konteks untuk opsi pengaturan cepat, tema, atau menutup aplikasi. |

---

## ⚙️ Panel Pengaturan (Settings Window)

Akses menu pengaturan lewat klik kanan pada pulau -> **Settings / Control Panel** atau tombol gir di bilah Launcher:
* **Mode Overlay**: *All Applications*, *Whitelist*, atau *Blacklist*.
* **Auto-Fade on Fullscreen**: Menyembunyikan island secara otomatis saat bermain game layar penuh atau menonton video F11.
* **Theme Selector**: Ganti tema visual (*Dark Obsidian, Apple Light, Dark Frosted Glass, Frosted White*) secara instan.
* **Font Personalization**: Pilihan tipografi antara font *Coolvetica* bawaan khas Dynamic Island atau font sistem Windows lokal dengan pratinjau langsung.
* **Idle Widget Selector**: Pilih widget standby (*Clock, System CPU/RAM, Weather, Calendar Date*).
* **24-Hour Clock Toggle**: Beralih antara format jam 24 jam dan 12 jam (AM/PM).
* **Dual Activity Toggle**: Mengaktifkan tampilan ganda jam dan timer di mode idle.
* **Low Memory / Eco Mode**: Mematikan efek visual blur berat untuk komputer hemat daya (< 5 MB RAM).
* **Lock Position & Lock Expand**: Mengunci posisi dan mengunci mode expand pulau.
* **Run on Windows Startup**: Menjalankan aplikasi secara otomatis saat Windows dinyalakan.

---

## 🛠️ Build dari Source Code (Developer)

Jika ingin memodifikasi atau melakukan kompilasi sendiri dari source code:

### Prasyarat
* [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (v8.0.100 atau lebih baru)
* Windows 10 (versi 1903+) atau Windows 11 (x64)

### Langkah-langkah
```powershell
# 1. Clone repository
git clone https://github.com/HanifWijaya/DynamicIslandWannabe.git
cd DynamicIslandWannabe

# 2. Build Debug & Jalankan
dotnet run --project src/DynamicIsland.csproj

# 3. Publish Single-File Release Executable
dotnet publish src/DynamicIsland.csproj -c Release -o publish/
```
File executable mandiri siap pakai akan terbuat di folder `publish/DynamicIsland.exe`.

---

## 📄 Lisensi
Proyek ini dilisensikan di bawah [MIT License](LICENSE). Bebas digunakan, dimodifikasi, dan didistribusikan untuk keperluan pribadi maupun komersial.

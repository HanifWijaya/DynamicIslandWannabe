# Dynamic Island for Windows v1.0.0 — Official Release

Selamat datang di rilis perdana **Dynamic Island for Windows (v1.0.0)**! 🏝️✨

Aplikasi desktop overlay modern bergaya **Dynamic Island (iOS)** untuk Windows 10 & 11 (64-bit) yang melayang secara elegan di bagian tengah atas layar monitor (*top-center*), dirancang dengan animasi *fluid spring physics*, konsumsi memori super ringan (< 20 MB RAM), dan tanpa bloatware.

---

## 📦 Download Binary
Cukup unduh file executable mandiri (portable) di bawah ini dan klik ganda untuk menjalankannya. Tidak memerlukan instalasi runtime atau dependensi tambahan:

* 🚀 **`DynamicIsland.exe`** (~68.7 MB) — Single-file self-contained executable untuk Windows 10/11 x64.

---

## 🌟 Fitur Unggulan di Versi v1.0.0

### 🎵 1. Universal Media Player & Audio Suite
- **Dukungan Multi-Aplikasi**: Terhubung secara otomatis via Windows GSMTC ke Spotify Desktop, Apple Music, YouTube di browser (Chrome/Edge/Firefox), Netflix, dan VLC.
- **Tampilan Interaktif**: Cover album dengan lekukan halus, nama lagu & artis, badge aplikasi sumber, serta soundwave vektor yang berdenyut sesuai status audio.
- **iOS Scrubber Slider**: Penggeser durasi lagu modern tanpa celah dan tanpa thumb lingkaran yang mengganggu.
- **Integrated Volume Slider**: Kontrol volume slider bergaya iOS Control Center langsung di Expanded View, lengkap dengan ikon speaker dinamis (*mute / low / medium / high*) dan tombol mute instan.

### 🎤 2. Smart Karaoke Synced Lyrics
- **Lirik Sinkron Real-time**: Pengambilan lirik otomatis dari NetEase & LRCLIB API.
- **Smooth Auto-Scroll**: Baris lirik yang aktif otomatis bergeser ke tengah layar dengan highlight halus dan mask gradien atas-bawah.
- **Click-to-Seek**: Klik baris lirik mana pun untuk langsung melompat (*seek*) ke bagian lagu tersebut.

### ⏱️ 3. Pomodoro Focus Timer & Stopwatch Suite
- **Cincin Progres Melingkar Dinamis**: Busur lingkaran timer selalu dimulai dari 100% penuh untuk durasi berapa pun (30 detik, 1 menit, 15 menit, 25 menit, dst.) dan berkurang searah jarum jam secara presisi.
- **Pengaturan Waktu Fleksibel**:
  - Tombol penyesuai cepat detik: `[-1m] [-15s] [ ▶/⏸ ] [+15s] [+1m]`.
  - Preset instan: `[ 30s ] [ 5m ] [ 25m ] [ 45m ] [ ⚙ Atur ]`.
  - **Drawer Stepper Menit & Detik**: Buka dialog pengaturan presisi dengan mengklik tombol `⚙ Atur` atau mengklik angka jam besar.
  - **Mode Stopwatch**: Menghitung waktu maju (*count-up*) secara realtime.
- **Alert Sinematik "Time's Up!"**:
  - Getaran *haptic tremor* halus pada sumbu X dan efek pernapasan *breathing pulse* pada skala pulau.
  - Border pulau berkedip dengan pendaran oranye Pomodoro dan teks tebal **"Time's up!"**.
  - Klik di mana saja untuk mematikan alarm getar seketika.
- **Dual Capsule Mode**: Menampilkan jam digital dan timer berdampingan secara minimalis (`14:30 | 00:30`) saat idle.

### 🏠 4. Floating Home Dock Bar & Launcher Tray (Activity Switcher)
- **Home Dock Bar**: Bilah navigasi kapsul mengambang (`[ 🏠  🕒  🎵  ⏱ ]`) yang otomatis muncul di bawah pulau saat mode *Expanded* maupun saat pulau di-hover pada mode *Standby*.
- **Launcher Tray**: Panel peluncur aktivitas bergaya ubin (*app tiles*) ala iOS untuk beralih instan antara **Standby Mode**, **Now Playing**, **Pomodoro Focus Timer**, dan **Settings**.

### 🔔 5. Windows Notification Banner
- **Animasi Morphing Banner (`360 x 58 px`)**: Pulau bertransformasi secara mulus saat notifikasi Windows masuk, menampilkan lencana ikon aplikasi, nama pengirim, dan pratinjau isi pesan.
- **Branding Aplikasi Adaptif**: Mengenali Discord, WhatsApp, Telegram, Kalender, Email, dan Sistem Windows dengan warna aksen khas serta ikon vektor khusus.
- **Hover Pause & Auto-Dismiss**: Otomatis tertutup dalam 4.5 detik, dan timer dismiss otomatis dijeda saat mouse diarahkan ke banner.

### 🧭 6. Contextual Standby Widgets
Pilih widget yang aktif saat pulau sedang *Standby / Idle* melalui menu Settings:
- 🕒 **Jam Digital**: Format 12-jam (AM/PM) atau 24-jam.
- ⚡ **Beban CPU & RAM**: Monitor penggunaan prosesor dan memori secara langsung dengan Win32 kernel P/Invoke (< 0.001ms overhead, zero allocation).
- ⛅ **Cuaca & Temperatur**: Kondisi cuaca dan suhu lokal realtime dari Open-Meteo dengan IP geolocation dan smart cache.
- 📅 **Kalender & Hari**: Menampilkan hari dan tanggal lengkap (misal: *Sel, 27 Okt*).

### 📌 7. Lock Expanded View & Lock Position
- **📌 Lock Expanded View**: Kunci panel kontrol pulau agar tetap terbuka lebar meskipun mouse menjauh.
- **🔒 Lock Position**: Kunci posisi pulau agar tidak tergeser secara tidak sengaja saat mouse drag.

### 🎨 8. Glassmorphism & Visual Theme Engine
- **Desktop Glass Frost**: Sampling backbuffer desktop Windows asli untuk efek kaca buram transparan (*frosted glass*).
- **4 Pilihan Tema**:
  1. **Dark Obsidian** (Aksen gelap khas Apple)
  2. **Apple Light Mode** (Putih mutiara semi-transparan dengan aksen charcoal)
  3. **Frosted Glass / Aero** (Kaca transparan dengan border kristal)
  4. **Pure OLED Black** (Hitam pekat 100% tanpa border untuk layar OLED)

### 🍃 9. Eco Mode & Performa Ekstrem
- **Konsumsi Memori Sangat Rendah**: < 20 MB pada mode normal dan **< 5 MB** pada *Low Memory Mode*.
- **Auto-Throttle**: Pemangkasan *working set* agresif saat idle dan penonaktifan otomatis saat bermain game layar penuh (*fullscreen*) atau saat layar mati.

---

## 🛠️ Persyaratan Sistem
- **OS**: Windows 10 (versi 1903 atau lebih baru) / Windows 11 (64-bit).
- **Arsitektur**: x64.
- **Runtime**: Tidak diperlukan (sudah terintegrasi mandiri di dalam single-file executable).

---

## 🙏 Ucapan Terima Kasih
Terima kasih kepada seluruh kontributor dan pengguna yang telah menguji coba dan memberikan masukan berharga selama proses pengembangan!

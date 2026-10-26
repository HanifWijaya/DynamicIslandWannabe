# 🏝️ Dynamic Island Feature Roadmap & Architecture Plan

Dokumen ini mendokumentasikan peta jalan pengembangan fitur **Dynamic Island Windows** yang mencakup integrasi sistem, produktivitas, visual & tema, serta notifikasi pintar desktop.

---

## 📌 Status Pengembangan Saat Ini (Milestone Selesai)

- [x] **Spotify Media Player**: Integrasi GSMTC & Web API (Cover album, track info, play/pause, next/prev, scrubbing slider, vector soundwave).
- [x] **Smart Karaoke Synced Lyrics**:
  - Live LRC fetching & timing synchronization.
  - Auto-scrolling dengan fokus baris aktif di tengah.
  - Tipografi **Coolvetica Balanced** (+20 advance width, natural kerning).
  - Mask gradien atas & bawah tanpa garis potong tajam.
  - Ikon mikrofon panggung karaoke 45°.
- [x] **Smart Contextual Idle**:
  - Kapsul jam digital minimalis (`88 x 28 px`, font Coolvetica).
  - Pengaturan format jam 12 Jam vs 24 Jam di Control Panel / Settings.
  - Efisiensi daya ekstrem (< 0.1% CPU saat idle).
- [x] **Interactive Hover Hub**:
  - Kapsul melebar secara elastis menjadi `208 x 34 px` saat kursor didekatkan.
  - Menampilkan tanggal lengkap, jam digital, shortcut pembuka Spotify, dan tombol Settings.
  - Auto-collapse kembali ke jam setelah 400ms kursor menjauh.
- [x] **Overlay Management & Multi-Display**:
  - Mode: All Applications, Whitelist, dan Blacklist.
  - Deteksi Fullscreen Eksklusif (Game / Video F11) tanpa salah mendeteksi jendela ter-maksimalkan.
  - Self-contained single-file output di `dist/DynamicIsland.exe`.

---

## 🔥 TOP PRIORITY: Smart Direct-Target Lyrics Animation & Eco Mode *(Active Sprint)*

Fokus: Menghadirkan kembali animasi halus lirik (*scale zoom* & *cross-fade* ala iOS Dynamic Island / Apple Music) dengan konsumsi memori terkendali (< 20 MB), dilengkapi switch **"Low Memory / Eco Mode"** di menu Settings untuk opsi konsumsi ultra-rendah (< 5 MB).

| Fitur | Deskripsi | Prioritas | Status |
| :--- | :--- | :--- | :--- |
| **Smart Direct-Target Lyrics Animation** | Animasi scale (`1.0x -> 1.05x`) dan cross-fade opacity (`0.38 -> 1.0`) yang hanya menargetkan 2 baris aktif secara cerdas di code-behind tanpa membebani 100+ baris lirik lainnya. | P0 (Kritis) | ✅ Selesai |
| **Low Memory / Eco Mode Toggle** | Opsi switch di Control Panel / Settings untuk mematikan sampling blur backdrop dan animasi lirik bagi pengguna yang menginginkan RAM seminimal mungkin (~3 MB). | P0 (Kritis) | ✅ Selesai |

---

## 🚀 Fase 1: System HUD & Hardware Feedback *(Selesai)*

Fokus: Mengintegrasikan pulau dengan respon perangkat keras dan kontrol sistem Windows.

| Fitur | Deskripsi | Status |
| :--- | :--- | :--- |
| **Dynamic Volume HUD** | Saat roda mouse diputar atau tombol volume keyboard ditekan, pulau bertransformasi menampilkan slider volume dinamis + ikon speaker adaptif (mute/low/high). | ✅ Selesai |
| **Screen Brightness HUD** | Menampilkan slider persentase kecerahan layar monitor saat diatur via keyboard / slider. | ✅ Selesai |
| **Battery & Charging Alert** | Animasi kapsul penanda saat laptop mulai dicas atau baterai mencapai titik kritis (< 20%). | ✅ Selesai |
| **Caps Lock / Mute Indicator** | Pop-up ambient mikrofon ter-mute atau penanda tombol Caps Lock aktif. | ✅ Selesai |

---

## 🎨 Fase 1.5: Visual Personalization & Theme Engine *(Selesai)*

Fokus: Fleksibilitas estetika desktop dengan sistem tema modular siap pakai.

| Fitur | Deskripsi | Status |
| :--- | :--- | :--- |
| **Theme Engine (ResourceDictionary)** | Refactor warna hardcoded ke token warna dinamis (`IslandBackgroundBrush`, `PrimaryTextBrush`, dll). | ✅ Selesai |
| **Apple Light Mode Preset** | Tampilan putih mutiara semi-transparan (`#E8F6F6F8`) dengan tipografi charcoal (`#1D1D1F`) dan bayangan lembut. | ✅ Selesai |
| **Frosted Glass / Aero Preset** | Kaca buram transparan dengan pantulan highlight kristal pada border yang membaur dengan wallpaper. | ✅ Selesai |
| **OLED Pure Black Preset** | Hitam pekat 100% (`#000000`) dengan borderless edge untuk layar OLED. | ✅ Selesai |
| **Live Theme Selector di Settings** | Mengganti tema langsung secara instan tanpa jeda dari menu Settings. | ✅ Selesai |

---

## ⏳ Fase 2: Universal Media & Live Activities *(Tampungan Opsi 2)*

Fokus: Memperluas ke seluruh pemutar audio Windows serta menambahkan utilitas produktivitas *real-time*.

| Fitur | Deskripsi | Status |
| :--- | :--- | :--- |
| **Universal Media Provider** | Otomatis membaca media apa pun yang diputar di Windows (YouTube di Chrome/Edge, Apple Music, VLC, Netflix, Tidal) dengan badge ikon adaptif, pembersih judul/artis, dan lirik otomatis. | ✅ Selesai |
| **Pomodoro Focus Timer** | Fitur timer kerja 25 menit / istirahat 5 menit dengan hitungan mundur langsung di kapsul. | 📦 Backlog (Opsi 2) |
| **Mini Stopwatch & Lap Timer** | Stopwatch presisi yang bisa diakses cepat lewat klik di mode idle. | 📦 Backlog (Opsi 2) |
| **Download Progress Tracker** | Menampilkan persentase unduhan file dari browser langsung di pulau atas. | 📦 Backlog (Opsi 2) |

---

## 🔮 Fase 3: Smart Notification & Split-Island Hub *(Tampungan Opsi 3)*

Fokus: Visual tingkat lanjut dengan kapsul terbelah dan sistem antrean notifikasi.

| Fitur | Deskripsi | Status |
| :--- | :--- | :--- |
| **Split-Island Architecture** | Kapsul membelah menjadi dua pulau (`[ Kapsul Musik ]` + `[ Lingkaran Status / Timer ]`) saat ada 2 aktivitas berjalan bersamaan. | 📦 Backlog (Opsi 3) |
| **Windows Notification Banner** | Menangkap notifikasi pesan penting (Discord, WhatsApp, Telegram, Calendar) dan menampilkannya sebagai banner halus dari atas layar. | 📦 Backlog (Opsi 3) |
| **Custom Idle Widget Selector** | Pengguna dapat memilih widget idle di Settings: Jam Digital, Pemantau Suhu & CPU/RAM, atau Widget Cuaca. | 📦 Backlog (Opsi 3) |

---

## 📦 Fase 4: Binary Size Optimization & Distribution Footprint *(Tampungan Opsi)*

Fokus: Mengurangi ukuran file binary executable `.exe` agar lebih ringan dan cepat didistribusikan tanpa mengorbankan performa maupun kompatibilitas runtime.

| Fitur | Deskripsi | Target Ukuran | Status |
| :--- | :--- | :---: | :--- |
| **Self-Contained BCL Trimming (Uji Coba / Opsi 2)** | Menguji coba pemangkasan assembly Base Class Library (BCL) yang tidak terpakai menggunakan *safe partial trimming* pada mode *self-contained*, memangkas ukuran binary mandiri dari ~74 MB tanpa butuh instalasi runtime eksternal. | **~42 MB – 48 MB** | 📦 Backlog (Tahap Uji Coba) |
| **Framework-Dependent Single-File (Masa Mendatang / Opsi 1)** | Menghadirkan varian rilis ultra-ringan yang memanfaatkan .NET 8 Desktop Runtime bawaan Windows pengguna, menghasilkan file executable portabel super kecil. | **~2 MB – 3.5 MB** | 📦 Backlog (Masa Mendatang) |

# 🏝️ Dynamic Island 2.0 Feature Roadmap & Architecture Plan

Dokumen ini mendokumentasikan peta jalan pengembangan fitur **Dynamic Island Windows versi 2.0**. Fokus utama generasi 2.0 adalah bertransformasi dari sekadar media player & status HUD menjadi **Pusat Produktivitas Desktop (Next-Gen Desktop Productivity & Fluid Workflows)** yang mempermudah multitasking, pengelolaan file sementara, dan aktivitas *real-time*.

---

## 📌 Status Rilis v1.0.0 (Milestone Selesai ✅)

Fondasi utama aplikasi telah dirilis secara resmi di **v1.0.0**:
- [x] **Universal Media Player & Audio Suite**: GSMTC integration (Spotify, Apple Music, YouTube di browser, VLC, Netflix), iOS-style scrubber, volume slider terintegrasi, dan adaptive soundwave.
- [x] **Smart Karaoke Synced Lyrics**: LRC parsing real-time, auto-scroll terpusat, Coolvetica typography, dan click-to-seek.
- [x] **Pomodoro Focus Timer & Stopwatch Suite**: Visual ring progress adaptif 100%, drawer stepper menit/detik, alarm haptic tremor "Time's up!", dan Dual Capsule mode.
- [x] **Floating Home Dock Bar & Launcher Tray**: Kapsul dock melayang (`[ 🏠  🕒  🎵  ⏱ ]`) dan ubin peluncur aktivitas interaktif.
- [x] **Windows Notification Banner**: Morphing banner (`360 x 58 px`) dengan identifikasi otomatis Discord, WhatsApp, Telegram, Mail, dan Sistem.
- [x] **Contextual Standby Widgets**: Pilihan widget idle (Jam Digital 12/24 jam, CPU & RAM monitor kernel P/Invoke, Cuaca Open-Meteo, Kalender).
- [x] **Pin & Position Controls**: Fitur *Lock Expanded View* dan *Lock Position* anti-geser.
- [x] **Visual Personalization & Theme Engine**: Dark Obsidian, Apple Light Mode, Frosted Glass / Aero, dan Pure OLED Black.
- [x] **Advanced Typography & Dynamic Font Customization**: Dukungan pergantian font real-time (Coolvetica, Segoe UI Variable, Bahnschrift DIN, Cascadia Code, dan font sistem Windows) dengan live preview dan persistensi otomatis.
- [x] **Eco Mode & Performance**: Konsumsi memori ultra-rendah (< 20 MB normal, < 5 MB Low Memory Mode).

---

## 🗺️ Roadmap 2.0: Peta Jalan Pengembangan

```mermaid
flowchart LR
    M21["Milestone 2.1<br><b>File Tray & Drop Shelf</b><br>(Top Priority)"] --> M22["Milestone 2.2<br><b>Clipboard & Screenshot Staging</b>"]
    M22 --> M23["Milestone 2.3<br><b>Split-Island Architecture</b>"]
    M23 --> M24["Milestone 2.4<br><b>Download Progress Tracker</b>"]
    M24 --> M25["Milestone 2.5<br><b>Binary Trimming & Distribution</b>"]
    M25 --> M26["Milestone 2.6<br><b>Calendar & Productivity Scheduler</b><br>(Hybrid)"]
```

---

## 🔥 Milestone 2.1: File Tray & Drag-and-Drop Staging Shelf *(Selesai ✅)*

Fokus: Menghadirkan **File Tray (Drop Shelf)** pada Dynamic Island sebagai tempat singgah sementara file saat berpindah jendela, workspace, atau aplikasi tanpa perlu membagi layar (*split screen*) atau mengotori desktop.

| Fitur | Deskripsi | Prioritas | Status |
| :--- | :--- | :---: | :---: |
| **Interactive Drop Zone Morphing** | Saat kursor mouse membawa file di atas/mendekati Dynamic Island (`DragEnter` / `DragOver`), pulau bertransformasi elastis menampilkan zona *"Drop files here"* dengan border beranimasi halus. | **P0 (Kritis)** | ✅ Selesai (v2.1.0) |
| **File Staging Shelf UI (Carousel / Grid)** | Menampilkan kartu file sementara di expanded view: ikon sistem Windows (Shell32 / `SHGetFileInfo`), thumbnail mini gambar non-blocking, nama file terpotong rapi, dan ukuran terformat (KB/MB). | **P0 (Kritis)** | ✅ Selesai (v2.1.0) |
| **Smooth Drag-Out to External Apps** | Pengguna dapat menyeret file yang tertampung di tray keluar (`DoDragDrop`) langsung ke aplikasi target: browser (unggah form, ChatGPT, WhatsApp Web), email, Slack, Discord, atau folder Explorer. | **P0 (Kritis)** | ✅ Selesai (v2.1.0) |
| **Zero-Lock File Handling & Lazy Thumbnail** | Mengakses file dengan *read-only stream* dan melepaskan file handle seketika (`BitmapCacheOption.OnLoad`) agar file di disk tidak terkunci (*file in use*) dan RAM tetap < 20 MB. | **P0 (Kritis)** | ✅ Selesai (v2.1.0) |
| **Quick Actions per File** | Tombol aksi cepat pada tiap kartu file: Hapus dari tray (`✕`), Buka file (`Enter`), Salin path file (`Copy Path`), dan Tampilkan di File Explorer. | **P1 (Tinggi)** | ✅ Selesai (v2.1.0) |
| **Batch Management & Clear All** | Tombol *"Clear All"* untuk mengosongkan tray seketika, serta opsi drag-out multi-file secara serentak. | **P1 (Tinggi)** | ✅ Selesai (v2.1.0) |
| **Dual-Capsule & Dock Bar Indicator** | Saat tray berisi file, kapsul idle menampilkan badge counter (misal: `14:30 | 📁 3`) dan Floating Dock Bar menambahkan tombol akses cepat File Tray (`📁`). | **P1 (Tinggi)** | ✅ Selesai (v2.1.0) |
| **Launcher Tray & ViewMode Integration** | Menambahkan `ActiveViewMode.FileTray` dan ubin aplikasi baru di Launcher Tray untuk beralih langsung ke File Shelf kapan saja. | **P1 (Tinggi)** | ✅ Selesai (v2.1.0) |

---

## 📋 Milestone 2.2: Productivity Clipboard & Quick Screenshot Hub (Selesai ✅)

Fokus: Memperluas kapabilitas staging file tanpa harus melakukan drag-and-drop manual dari layar.

| Fitur | Deskripsi | Prioritas | Status |
| :--- | :--- | :---: | :---: |
| **Clipboard File & Screenshot Listener** | Win32 `AddClipboardFormatListener` event-driven: otomatis menangkap hasil tangkapan layar (`Win+Shift+S`) atau file salinan Explorer (`Ctrl+C`) ke dalam File Tray dengan Dynamic Island banner toast, tanpa membaca teks biasa (privasi aman). | P1 | ✅ Selesai (v2.2.0) |
| **Persistent vs Auto-Dismiss Shelf** | Pilihan perilaku shelf di Settings: tetap tersimpan (*persistent*), atau otomatis terhapus setelah berhasil di-drag keluar ke aplikasi lain (*drag-to-clear*). | P2 | ✅ Selesai (v2.2.0) |
| **Quick Share & Context Menu** | Menu konteks klik kanan modern pada item shelf: Salin File ke Clipboard, Tampilkan di Explorer, Kompres ke .ZIP otomatis, dan Buka File. | P2 | ✅ Selesai (v2.2.0) |

---

## 🔮 Milestone 2.3: Split-Island Architecture & Spotify Live Synced Lyrics (Selesai ✅)

Fokus: Visual tingkat lanjut dengan kapsul terbelah saat dua aktivitas berjalan secara simultan serta integrasi Spotify Live Synced Lyrics.

| Fitur | Deskripsi | Prioritas | Status |
| :--- | :--- | :---: | :---: |
| **Physics-Based Split-Island** | Pulau membelah secara organik menjadi dua kapsul terpisah: satu untuk media primer (`190px`) dan satu kapsul sekunder (`240px`) untuk Spotify Live Synced Lyrics atau status sekunder (`[ ⏱ Timer / 📁 Counter ]`). | P1 | ✅ Selesai (v2.3.0) |
| **Spotify Live Synced Lyrics Capsule** | Secondary pill menampilkan baris lirik lagu yang sedang aktif secara real-time (*live ticker*) dengan animasi slide-fade transisi antar-baris lirik. | **P0 (Kritis)** | ✅ Selesai (v2.3.0) |
| **Independent Capsule Expansion (Karaoke Card)** | Mengklik kapsul lirik sekunder memperluasnya menjadi *Floating Karaoke Card* (`320x180px`) independen dengan autoscroll lirik tersinkronisasi dan click-to-seek, tanpa memperbesar kapsul musik primer. | **P0 (Kritis)** | ✅ Selesai (v2.3.0) |
| **Seamless Contextual Merging** | Saat musik dijeda (*paused*), dihentikan, atau lagu instrumental (tanpa lirik), kapsul lirik otomatis memudar dan menyatu kembali (*merge*) ke pulau tunggal (`270px`). Dilengkapi toggle pengaturan di Settings. | P1 | ✅ Selesai (v2.3.0) |

---

## 🌐 Milestone 2.4: Live Activities & Download Progress Tracker (Selesai ✅)

Fokus: Menghadirkan pelacak progres *real-time* untuk unduhan file dan transfer data Windows langsung pada Widget Standby Dynamic Island.

| Fitur | Deskripsi | Prioritas | Status |
| :--- | :--- | :---: | :---: |
| **Standby Download & Network Widget** | Opsi widget standby ke-5 di Settings (`📥 Download & Jaringan`) yang menampilkan kecepatan live transfer data, persentase unduhan aktif (Browser / Steam), dan status idle secara elegan. | P2 | ✅ Selesai (v2.4.0) |
| **Multi-Source Download Monitoring** | Deteksi unduhan browser (Chrome, Edge, Firefox) dan seluruh library Steam secara native via manifest parsing (`appmanifest_*.acf`) dan FileSystemWatcher. | P2 | ✅ Selesai (v2.4.0) |
| **Direct Interactive Actions** | Mengklik widget unduhan di mode standby langsung membuka tab unduhan Steam (`steam://open/downloads`) atau menyorot file hasil unduhan di File Explorer. | P2 | ✅ Selesai (v2.4.0) |

---

## 📦 Milestone 2.5: Binary Footprint Trimming & Deployment Excellence (Selesai ✅)

Fokus: Optimalisasi ukuran file binary executable `.exe` agar semakin portabel dan mudah didistribusikan.

| Fitur | Deskripsi | Target Ukuran | Status |
| :--- | :--- | :---: | :---: |
| **Safe Partial BCL Trimming** | Pemangkasan assembly Base Class Library (BCL) yang tidak terpakai pada mode *self-contained* dengan proteksi penuh root assembly WPF (`TrimmerRootAssembly`), memangkas binary mandiri dari ~68–72 MB menjadi ~38–45 MB tanpa butuh runtime eksternal. | **~38 MB – 45 MB** | ✅ Selesai (v2.5.0) |
| **Framework-Dependent Single-File Variant** | Menyediakan profil varian alternatif ultra-ringan yang memanfaatkan .NET 8 Desktop Runtime bawaan Windows pengguna (`/p:SelfContained=false`). | **~2.5 MB – 4 MB** | ✅ Selesai (v2.5.0) |
| **Zero-Thrash Adaptive Throttling** | Timer polling latar belakang (unduhan, fullscreen 2.5s back-off) dan single-shot idle memory trim menghilangkan beban CPU dan micro-stutter secara menyeluruh. | **0.0% CPU Idle** | ✅ Selesai (v2.5.0) |

---

## 📅 Milestone 2.6: Dynamic Calendar & Productivity Scheduler (Opsi 3: Hybrid)

Fokus: Menghadirkan pusat agenda, jadwal harian, to-do list, dan pengingat waktu langsung pada Dynamic Island desktop dengan pendekatan hibrida offline & cloud.

### 🚀 Fase 1: Local Agenda & Interactive Schedule Card (Selesai ✅)
| Fitur | Deskripsi | Prioritas | Status |
| :--- | :--- | :---: | :---: |
| **Local Schedule Persistence** | Penyimpanan agenda/to-do lokal dalam format JSON (`schedules.json`) yang persisten antar-sesi. | **P0 (Kritis)** | ✅ Selesai (v2.6.0) |
| **Schedule Expanded View UI** | Tampilan Island saat diperluas (`IslandState.Schedule`) memuat header tanggal, timeline card kegiatan, pill kategori, dan status to-do. | **P0 (Kritis)** | ✅ Selesai (v2.6.0) |
| **Inline Quick-Add Bar** | Input cepat di dalam kartu Island untuk menambah agenda baru (Judul + Jam pelaksanaan) tanpa membuka jendela terpisah. | **P0 (Kritis)** | ✅ Selesai (v2.6.0) |
| **Proactive Island Reminder Banner** | Pengingat otomatis di Island beberapa menit sebelum kegiatan berlangsung dengan banner notifikasi dan peringatan visual. | **P1 (Tinggi)** | ✅ Selesai (v2.6.0) |
| **Idle Date Widget & Dock Button** | Klik pada widget tanggal di mode standby langsung membuka kartu jadwal; tombol akses cepat `📅` di Floating Dock Bar. | **P1 (Tinggi)** | ✅ Selesai (v2.6.0) |

### 🔮 Fase 2: iCal / WebCal Cloud Sync (Selesai ✅)
| Fitur | Deskripsi | Prioritas | Status |
| :--- | :--- | :---: | :---: |
| **Calendar Feed URL Integration** | Input URL rahasia `.ics` dari Google Calendar / Outlook di menu Settings. | P1 | ✅ Selesai (v2.6.1) |
| **Background VEVENT Parser** | Pengambilan dan parsing berkala jadwal cloud tanpa memblokir UI thread, otomatis menggabungkan event ke timeline hari ini. | P1 | ✅ Selesai (v2.6.1) |
| **Read-Only Cloud Indicator** | Badge visual pembeda antara agenda lokal manual dan event kalender eksternal. | P2 | ✅ Selesai (v2.6.1) |

### ⚡ Fase 3: Smart Meeting Launcher, Focus Timer Bridge & Live Schedule Island (Selesai ✅)
| Fitur | Deskripsi | Prioritas | Status |
| :--- | :--- | :---: | :---: |
| **Meeting Link Auto-Detector & 1-Click Join** | Deteksi otomatis link rapat online (Google Meet, Zoom, Microsoft Teams, Webex, Discord) dari lokasi/deskripsi dengan tombol cepat `[ 🚀 Gabung ]` yang langsung membuka browser. | **P0 (Kritis)** | ✅ Selesai (v2.6.2) |
| **Direct Pomodoro / Focus Timer Bridge** | Tombol `[ ⏱️ Fokus ]` di tiap kartu agenda untuk langsung menyinkronkan tugas ke Pomodoro Focus Timer dan memulai sesi produktivitas. | **P0 (Kritis)** | ✅ Selesai (v2.6.2) |
| **Actionable Reminder Banner (Join & Snooze)** | Banner notifikasi pulau kini dilengkapi tombol interaktif: langsung gabung ke meeting (`🚀 Gabung`) atau tunda pengingat 5 menit (`⏰ Tunda`). | **P1 (Tinggi)** | ✅ Selesai (v2.6.2) |
| **Ongoing Event Live Capsule Pill** | Indikator visual real-time pada kapsul Standby/Idle saat ada kegiatan yang sedang berlangsung (*happening now*) dengan badge aktif. | **P1 (Tinggi)** | ✅ Selesai (v2.6.2) |
| **Schedule Category & Filter Tabs** | Navigasi tab/filter instan di kartu jadwal (`Semua`, `📅 Event`, `☑️ To-Do`, `☁️ Cloud`) untuk menyortir agenda harian dengan cepat. | **P1 (Tinggi)** | ✅ Selesai (v2.6.2) |

---

## 📐 Arsitektur Teknis File Tray (Milestone 2.1)

```
[ Windows Explorer / Desktop / Browser ]
             │  (Drag File)
             ▼
┌───────────────────────────────────────────────┐
│ Dynamic Island Window (MainWindow.xaml)       │
│  - AllowDrop = True                           │
│  - DragEnter / DragOver -> Morph to Drop Zone │
└──────────────────────┬────────────────────────┘
                       │ (Drop DataFormats.FileDrop)
                       ▼
┌───────────────────────────────────────────────┐
│ FileTrayService.cs                            │
│  - Staging collection (ObservableCollection)  │
│  - Shell32 Icon extraction (SHGetFileInfo)    │
│  - Non-locking thumbnail loader (OnLoad)      │
│  - File metadata formatting (Size, Ext)       │
└──────────────────────┬────────────────────────┘
                       │
       ┌───────────────┴───────────────┐
       ▼                               ▼
┌─────────────────────────┐  ┌─────────────────────────┐
│ IslandViewModel.cs      │  │ Floating Home Dock Bar  │
│  - ActiveViewMode.Tray  │  │  - [📁] Tray Button     │
│  - TrayFileItems        │  │  - Counter Badge        │
│  - DualCapsule Counter  │  │                         │
└─────────────────────────┘  └─────────────────────────┘
       │
       ▼ (DragOut)
[ DragDrop.DoDragDrop -> Target Application ]
```

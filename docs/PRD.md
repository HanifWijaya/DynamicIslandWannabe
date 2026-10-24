# Product Requirement Document (PRD)
## Dynamic Island for Windows (Spotify Controller)

**Document Version:** 1.0.0  
**Target Platform:** Windows 10 & Windows 11 (x64)  
**Status:** Approved for Implementation  

---

## 1. Executive Summary & Vision
Aplikasi **Dynamic Island for Windows** menghadirkan pengalaman interaksi *island overlay* ala iOS ke desktop Windows. Bertengger elegan di bagian tengah atas layar monitor, Dynamic Island memberikan informasi kontekstual yang dinamis tanpa mengganggu alur kerja pengguna.

Fokus tahap awal (MVP) adalah **Spotify & Media Playback Control**: mendeteksi musik yang sedang diputar di Spotify desktop secara otomatis, menampilkan album art & nama lagu, serta menyediakan kontrol interaktif (Play, Pause, Next, Previous) melalui animasi morphing yang halus dan responsif.

---

## 2. Target Persona & User Scenarios

| Persona | Kebutuhan Utama | Nilai Tambah |
| :--- | :--- | :--- |
| **Multitasker / Developer** | Mengontrol musik saat sedang coding/bekerja tanpa berpindah window (*Alt+Tab*). | Glanceable info di puncak layar; interaksi sekejap saat di-hover. |
| **Gamer & Content Creator** | Overlay minimalis yang tidak menutupi UI penting dan otomatis sembunyi saat game fullscreen. | Estetis, ringan (<60MB RAM), tidak lag, auto-hide on fullscreen. |
| **Audiophile / Casual Listener** | Melihat judul lagu & cover art yang sedang diputar di Spotify. | Album art animasi, dynamic visualizer. |

---

## 3. Core Features & Functional Requirements

### 3.1. Media Integration (Windows SMTC)
- **Automatic Detection**: Menggunakan API native `Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager` (WinRT). Tidak memerlukan kredensial Spotify Web API atau token internet.
- **Track Metadata**:
  - Judul Lagu (*Title*)
  - Artis (*Artist*)
  - Cover Art (*Thumbnail Stream / Image*)
- **Playback States**: Sinkronisasi status Play / Pause / Stopped secara realtime via event listener SMTC.
- **Playback Controls**: Mengirim perintah WinRT:
  - `TryPlayAsync()`
  - `TryPauseAsync()`
  - `TrySkipNextAsync()`
  - `TrySkipPreviousAsync()`

### 3.2. Island States & Interaction Design

```mermaid
stateDiagram-v2
    [*] --> Idle: Tidak ada lagu diputar
    Idle --> Compact: Musik dimainkan di Spotify
    Compact --> Expanded: Hover mouse / Klik pada island
    Expanded --> Compact: Mouse leave / Klik di luar
    Compact --> Idle: Spotify ditutup / musik stop
```

#### State 0: Idle / Hidden
- **Visual**: Ukuran pill sangat kecil (lebar ~80px, tinggi ~16px) transparan gelap atau dapat diatur auto-hide ketika tidak ada media yang aktif.
- **Behavior**: Click-through jika hidden, agar tidak mengganggu klik di puncak layar.

#### State 1: Compact (Music Playing)
- **Visual**: Pill lonjong melayang (misal: lebar ~220px, tinggi ~36px).
- **Komponen**:
  - Kiri: Mini album art (rounded square) atau ikon Spotify hijau.
  - Tengah: Teks judul lagu & artis (scrolling marquee jika judul panjang).
  - Kanan: Mini animated sound-wave / equalizer bars.
- **Behavior**: Always-on-top, mengapung di atas window lain.

#### State 2: Expanded (Detailed Controller)
- **Trigger**: Mouse hover atau klik pada pill compact.
- **Visual**: Pill membesar secara dinamis (misal: lebar ~340px, tinggi ~120px) dengan animasi spring yang bouncy.
- **Komponen**:
  - Album art resolusi lebih besar dengan rounded corners.
  - Judul lagu lengkap dan nama artis.
  - Timeline progress bar (durasi lagu & posisi saat ini).
  - Tombol kontrol interaktif:
    - ⏮ **Previous**
    - ⏯ **Play / Pause** (ikon dinamis)
    - ⏭ **Next**
- **Behavior**: Mouse meninggalkan area island -> otomatis menciut kembali ke status Compact dalam 400ms.

---

## 4. Window & Display Specifications

1. **Screen Positioning**:
   - Terletak di `Top-Center` layar primer.
   - Posisi Y: Offset 8px–12px dari batas atas layar.
   - Mendukung High-DPI scaling (100%, 125%, 150%, 200%) tanpa blur atau pergeseran posisi.
2. **Window Style & Attributes**:
   - `AllowsTransparency = True` / `WS_EX_LAYERED`.
   - `WindowStyle = None` (borderless, tanpa title bar native).
   - `ShowInTaskbar = False` & `WS_EX_TOOLWINDOW` (tidak mengotori taskbar dan Alt+Tab switcher).
   - Efek latar belakang: Gelap pekat (Dark mode `#121212` atau `#000000` dengan opacity ~88%) berpadu dengan border halus (*1px rgba(255,255,255,0.1)*).
3. **Smart Fullscreen Handling**:
   - Mendeteksi apakah jendela aktif pengguna sedang dalam mode Fullscreen (misal saat gaming atau menonton film). Jika fullscreen terdeteksi, island otomatis bersembunyi.

---

## 5. Technical Architecture & Tech Stack

```mermaid
flowchart TD
    subgraph Windows System
        SP[Spotify Desktop App] <-->|Audio & Media Session| SMTC[Windows SMTC WinRT API]
        FSC[Win32 API: Foreground Fullscreen Checker]
    end

    subgraph Dynamic Island Core
        SC[Media Session Controller] <-->|Subscribes & Controls| SMTC
        WM[Window Manager & Positioning] <-->|DPI & Fullscreen Sync| FSC
        ST[Island State Machine] -->|State: Idle / Compact / Expanded| UI[WPF / UI Rendering Engine]
        SC -->|Track Metadata & Events| ST
    end

    subgraph Interactive UI
        UI -->|Render| PILL[Fluid Morphing Island Pill]
        PILL -->|User Clicks Prev/Play/Next| SC
    end
```

### Stack Selection Analysis:
Berdasarkan verifikasi sistem pengguna:
- **.NET 8.0 SDK (8.0.303)** sudah terpasang aktif di environment.
- **Node.js (v24.11.1) & npm (11.1.0)** sudah terpasang.
- **Rust / Cargo** belum terpasang.

**Pilihan Implementasi Utama**:
- **C# / .NET 8 (WPF dengan Modern UI / Fluent & WinRT)**
  - Mengapa? Akses langsung ke `Windows.Media.Control` tanpa dependensi eksternal, footprint RAM sangat kecil (~30–45MB), startup instan, dan siap dikompilasi langsung tanpa perlu setup compiler Rust bergiga-giga.
  - Untuk animasi morphing fluid: Menggunakan WPF `Storyboard` dengan `CubicEase` / `ElasticEase` pada `Width`, `Height`, dan `CornerRadius`.

---

## 6. Non-Functional Requirements (NFR)

| Kategori | Target Kriteria |
| :--- | :--- |
| **Memory Footprint** | <= 50 MB RAM saat idle; <= 65 MB RAM saat playback & expanded. |
| **CPU Usage** | <= 0.5% CPU saat idle; <= 2% CPU saat animasi ekspansi berjalan. |
| **Responsiveness** | Reaksi tombol Play/Pause/Next terhadap Spotify < 100 ms. |
| **Startup Time** | Cold start < 1 detik. |
| **Resilience** | Tidak crash saat Spotify ditutup tiba-tiba; otomatis reconnect saat Spotify dibuka kembali. |

---

## 7. Implementation Roadmap & Milestones

- **Phase 1: Project Setup & SMTC Listener Service**
  - Inisialisasi project .NET 8 WPF modern.
  - Implementasi `SpotifyMediaService` menggunakan `GlobalSystemMediaTransportControlsSessionManager`.
  - Verifikasi penerimaan data lagu & kontrol play/pause via unit test / console log.
- **Phase 2: Floating Pill Overlay & Dynamic Layout**
  - Pembuatan window frameless, transparan, top-center, Always-On-Top, dan tool-window.
  - Komponen UI: Compact layout (album art, title marquee, sound-wave icon) & Expanded layout (track progress, full controls).
- **Phase 3: Fluid Spring Animation & State Transitions**
  - Implementasi animasi morphing halus antara state Collapsed dan Expanded.
  - Integrasi mouse hover & click trigger.
- **Phase 4: Polishing & Edge Cases**
  - Fullscreen app detection (auto-hide).
  - Multi-monitor / DPI scale adaptation.
  - Build dan packaging standalone executable.

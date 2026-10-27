# Implementation Plan - Dynamic Island for Windows (Spotify Controller)

### Goal
Membangun aplikasi desktop overlay "Dynamic Island" untuk Windows 10/11 menggunakan .NET 8 (WPF + WinRT) yang melayang di top-center layar, menampilkan status Spotify secara realtime, dan menyediakan kontrol interaktif playback (Play/Pause, Next, Prev) dengan animasi morphing fluid.

---

### Assumptions
1. Pengguna menjalankan Windows 10 (versi 19041+) atau Windows 11 64-bit dengan .NET 8 SDK (8.0.303) yang telah terinstal.
2. Aplikasi Spotify desktop berjalan di mesin lokal dan terdaftar pada Windows System Media Transport Controls (SMTC).
3. Target Framework `net8.0-windows10.0.19041.0` digunakan agar WPF dapat langsung mengakses namespace `Windows.Media.Control` secara native tanpa library pihak ketiga.

---

### Plan

#### 1. Inisialisasi Proyek .NET 8 WPF & Konfigurasi WinRT Target
- **Files**: `DynamicIsland.sln`, `src/DynamicIsland.csproj`, `src/App.xaml`, `src/App.xaml.cs`
- **Change**:
  - Inisialisasi project WPF dengan TargetFramework `net8.0-windows10.0.19041.0`.
  - Konfigurasi `Nullable` enabled, `UseWPF` true, dan assembly metadata.
- **Verify**: Jalankan `dotnet build` dan pastikan build selesai dengan `0 Error`.

#### 2. Implementasi Model & Service Spotify SMTC
- **Files**: `src/Models/MediaTrackInfo.cs`, `src/Services/ISpotifyMediaService.cs`, `src/Services/SpotifyMediaService.cs`
- **Change**:
  - Buat model `MediaTrackInfo` (Title, Artist, AlbumArt Thumbnail `BitmapImage`, IsPlaying, Timeline).
  - Buat `SpotifyMediaService` yang membungkus `GlobalSystemMediaTransportControlsSessionManager`:
    - Event listener `CurrentSessionChanged` dan `MediaPropertiesChanged`.
    - Konversi thumbnail stream SMTC (`IRandomAccessStreamWithContentType`) ke WPF `BitmapImage`.
    - Method kontrol playback: `TogglePlayPauseAsync()`, `NextAsync()`, `PreviousAsync()`.
- **Verify**: Tulis tes/metode verifikasi konsol sederhana untuk mencetak judul lagu Spotify saat lagu berganti di desktop.

#### 3. Implementasi Base Window & Win32 Helpers (Top-Center, Frameless, ToolWindow)
- **Files**: `src/Helpers/WindowHelper.cs`, `src/Views/MainWindow.xaml`, `src/Views/MainWindow.xaml.cs`
- **Change**:
  - Buat `WindowHelper` dengan P/Invoke Win32: `SetWindowLong` untuk menyematkan flag `WS_EX_TOOLWINDOW` (sembunyi dari Alt+Tab/Taskbar) dan `HWND_TOPMOST`.
  - Atur properti XAML `MainWindow`: `AllowsTransparency="True"`, `WindowStyle="None"`, `Topmost="True"`, `Background="Transparent"`.
  - Implementasikan logika positioning: menghitung `PrimaryScreen.Bounds` dan DPI scaling agar island tepat berada di tengah atas layar dengan margin 10px.
- **Verify**: Jalankan `dotnet run`. Muncul jendela mengapung transparan di tengah atas layar tanpa ikon di taskbar.

#### 4. Pembuatan MVVM ViewModel & Command Binding
- **Files**: `src/ViewModels/ViewModelBase.cs`, `src/ViewModels/RelayCommand.cs`, `src/ViewModels/IslandViewModel.cs`, `src/Models/IslandState.cs`
- **Change**:
  - Implementasikan `ViewModelBase` (`INotifyPropertyChanged`) dan `RelayCommand`.
  - Buat enum `IslandState` (`Idle`, `Compact`, `Expanded`).
  - Buat `IslandViewModel` yang mengikat event `SpotifyMediaService` ke properti UI (`CurrentTrack`, `IsPlaying`, `CurrentState`).
  - Implementasikan command untuk `TogglePlayPause`, `Next`, `Previous`, `Expand`, dan `Collapse`.
- **Verify**: Build project dan verifikasi binding properti via unit test / debug logger.

#### 5. Desain Komponen Visual UI (Compact & Expanded Cards)
- **Files**: `src/Styles/Colors.xaml`, `src/Styles/Icons.xaml`, `src/Views/MainWindow.xaml`
- **Change**:
  - Definisikan warna dark glassmorphism (background `#0F0F11` dengan border halus `rgba(255,255,255,0.12)` dan drop shadow halus).
  - Buat layout Compact: Album art mini (24x24 rounded), marquee/scrolling text judul lagu & artis, mini audio bar indicator.
  - Buat layout Expanded: Album art resolusi besar (60x60), tombol kontrol melingkar (⏮ Prev, ⏯ Play/Pause, ⏭ Next), progress bar durasi.
- **Verify**: Jalankan aplikasi saat Spotify memutar lagu; metadata dan cover art muncul dengan format rapi di island.

#### 6. Implementasi Animasi Morphing Fluid (Spring Transition)
- **Files**: `src/Views/MainWindow.xaml`, `src/Views/MainWindow.xaml.cs`
- **Change**:
  - Implementasikan animasi WPF `Storyboard` dengan `CubicEase` / `QuadraticEase` untuk transisi ukuran:
    - Compact: Lebar 220px, Tinggi 36px, CornerRadius 18px.
    - Expanded: Lebar 340px, Tinggi 120px, CornerRadius 24px.
  - Implementasikan event trigger: `MouseEnter` memicu ekspansi; `MouseLeave` memicu `DispatcherTimer` (delay 400ms) untuk mengembalikan ukuran ke compact secara halus.
- **Verify**: Arahkan kursor mouse ke island; island membesar secara halus (*smooth spring effect*), dan mengecil kembali saat mouse menjauh.

#### 7. Integrasi Interaksi Kontrol Playback Spotify
- **Files**: `src/Views/MainWindow.xaml`, `src/Views/MainWindow.xaml.cs`
- **Change**:
  - Hubungkan tombol tombol UI Play/Pause, Skip Next, dan Skip Prev ke `IslandViewModel`.
  - Tangani feedback visual saat tombol diklik (efek scale / opacity feedback).
  - Pastikan tombol play/pause otomatis berganti ikon secara instan saat state lagu berubah.
- **Verify**: Klik tombol Play/Pause; playback Spotify lokal berhenti/berlanjut seketika. Klik Next; lagu di Spotify berganti dan info di island ter-update otomatis.

#### 8. Fitur Smart Fullscreen Auto-Hide & Polishing
- **Files**: `src/Helpers/FullscreenDetector.cs`, `src/ViewModels/IslandViewModel.cs`, `src/Views/MainWindow.xaml.cs`
- **Change**:
  - Tambahkan helper Win32 `GetForegroundWindow` dan `GetWindowRect` untuk mendeteksi apakah aplikasi latar depan sedang dalam mode fullscreen eksklusif (misal: game atau video fullscreen).
  - Sembunyikan window island (`Visibility = Collapsed`) saat fullscreen terdeteksi, dan tampilkan kembali saat keluar dari fullscreen.
  - Tangani kondisi Spotify ditutup (masuk ke state `Idle` atau tersembunyi rapi).
- **Verify**: Tekan F11 pada browser (mode fullscreen); island otomatis sembunyi. Tekan F11 kembali; island muncul kembali.

---

### Risks & Mitigations
| Risiko | Dampak | Mitigasi |
| :--- | :--- | :--- |
| **DPI Scaling Mismatch**: Island bergeser pada monitor 125%/150% scaling. | Visual tidak tepat di tengah atas. | Gunakan `VisualTreeHelper.GetDpi()` untuk menyesuaikan ukuran dan offset koordinat window. |
| **Thumbnail Stream WinRT Macet**: Cover art gagal dimuat jika Spotify belum cache gambarnya. | UI kosong / error saat konversi gambar. | Siapkan fallback icon default (ikon musik/Spotify vector) jika thumbnail `null` atau gagal di-decode. |
| **Mouse Hover Flicker**: Island berkedip membesar/mengecil saat kursor berada di tepi border. | Pengalaman UX terganggu. | Terapkan debounce timer 300–400ms pada `MouseLeave` sebelum mengecilkan ukuran window. |
| **Spotify Tidak Aktif**: Aplikasi crash saat memanggil session manager. | Crash saat startup. | Gunakan `try-catch` aman dan event-driven reconnect jika sesi SMTC Spotify belum tersedia. |

---

### Rollback Plan
- Setiap langkah dikerjakan secara modular (Service -> Window -> ViewModel -> UI -> Animation -> Detector).
- Jika ada kendala pada integrasi WinRT atau animasi, kode dapat di-revert per commit/file tanpa merusak fondasi proyek.
- Proyek memiliki skrip build yang dapat diverifikasi dengan `dotnet build` di setiap akhir tahapan.

---

## Phase 4: Optimisasi Runtime & Reduksi Build Size (Zero Animation & Design Changes)

### Goal
Mengoptimalkan efisiensi runtime (zero GC allocation pada Glass Mode backdrop & geometry caching) dan memangkas ukuran build binary secara signifikan melalui pembersihan packaging, pembuangan satellite localization foreign assemblies, dan safe assembly-level trimming, tanpa menyentuh satu pun logika animasi maupun desain visual.

### Assumptions
1. Seluruh font Coolvetica di-load melalui WPF assembly pack URI (`pack://application:,,,/DynamicIsland;component/Resources/Fonts/...`), sehingga penghapusan salinan fisik font dari disk (`CopyToOutputDirectory`) aman 100%.
2. WPF mendukung assembly-level trimming (`<TrimMode>partial</TrimMode>`) di .NET 8 tanpa merusak XAML runtime data-binding.
3. Folder `dist/` tidak disentuh (hanya konfigurasi `src/` yang dimutakhirkan).

### Plan

#### 1. Build Packaging & Asset Deduplication
- **Files**: `src/DynamicIsland.csproj`
- **Change**:
  - Hapus item `<Content Include="Resources\Fonts\*.*">` (duplikasi fisik disk); pertahankan hanya `<Resource Include="Resources\Fonts\*.*" />` (embedded resource).
  - Tambahkan `<SatelliteResourceLanguages>en</SatelliteResourceLanguages>` untuk mengeleminasi 14 folder bahasa runtime asing (~15–20 MB).
  - Pada Release PropertyGroup, aktifkan `<PublishTrimmed>true</PublishTrimmed>`, `<TrimMode>partial</TrimMode>`, dan `<SuppressTrimAnalysisWarnings>true</SuppressTrimAnalysisWarnings>`.
- **Verify**:
  - Jalankan `dotnet build src/DynamicIsland.csproj -c Release` (memastikan 0 error, 0 warning).
  - Jalankan headless test: `dotnet run --project src/DynamicIsland.csproj --no-build -- --test-dual-capsule`.

#### 2. Geometry Caching pada `UpdateIslandClip`
- **Files**: `src/MainWindow.xaml.cs`
- **Change**:
  - Tambahkan tracking state `_lastClipWidth`, `_lastClipHeight`, `_lastClipRadius`, `_cachedOuterGeom`, dan `_cachedInnerGeom`.
  - Jika dimensi dan radius saat dipanggil sama persis dengan panggilan sebelumnya (kondisi steady state idle/expanded), langsung gunakan geometry yang sudah di-cache tanpa instansiasi objek `RectangleGeometry` baru.
- **Verify**:
  - Jalankan `dotnet build src/DynamicIsland.csproj`.
  - Jalankan headless test: `dotnet run --project src/DynamicIsland.csproj --no-build -- --test-dual-capsule`.

#### 3. Reusable Backbuffer Capture pada Desktop Backdrop (Glass Mode)
- **Files**: `src/MainWindow.xaml.cs`
- **Change**:
  - Tambahkan `WriteableBitmap? _backdropWriteableBitmap` sebagai reusable GPU backbuffer.
  - Di dalam `UpdateDesktopBackdrop()`, jika dimensi target berubah, alokasikan `WriteableBitmap` sekali saja. Pada tick berikutnya dengan ukuran yang sama, gunakan `_backdropWriteableBitmap.Lock()`, tulis pixel langsung via `GetDIBits`, dan `AddDirtyRect(...)` lalu `Unlock()`.
  - Menghilangkan instansiasi `Imaging.CreateBitmapSourceFromHBitmap()` dan `DeleteObject(hBitmap)` yang terjadi setiap 500ms, sehingga alokasi memori GC per menit menjadi **0 bytes** (flatline memory).
- **Verify**:
  - Jalankan `dotnet build src/DynamicIsland.csproj`.
  - Jalankan headless test: `dotnet run --project src/DynamicIsland.csproj --no-build -- --test-dual-capsule`.

### Risks & Mitigations
| Risiko | Dampak | Mitigasi |
| :--- | :--- | :--- |
| **Trimming merusak XAML Binds** | Potensi crash saat launch jika reflection terpotong | Gunakan `<TrimMode>partial</TrimMode>` (bukan `full`), assembly DynamicIsland tidak di-trim reflection-nya. |
| **WriteableBitmap Locking Crash** | Visual backdrop macet jika thread deadlock | Bungkus `Lock()` dan `Unlock()` selalu dalam blok `try-finally` dengan verifikasi thread dispatcher. |
| **Font Resource Hilang** | Teks fallback ke Segoe UI | Pertahankan `<Resource>` embedded di assembly yang sudah sesuai pack URI XAML. |

### Rollback Plan
- Perubahan disimpan per langkah via Git. Jika ada kendala, dapat di-revert spesifik dengan `git checkout -- src/DynamicIsland.csproj src/MainWindow.xaml.cs`.

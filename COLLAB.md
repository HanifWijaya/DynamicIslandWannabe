# 🤝 Panduan Kolaborasi & Arsitektur Shell Modular (Dynamic Island & Mac Notch)

Dokumen ini menjadi rujukan kerja bersama (*collaboration blueprint*) untuk mengembangkan opsi gaya antarmuka ganda (**Dynamic Island** vs **Mac Notch**) serta fondasi sistem kustomisasi tema/skin modular ala Rainmeter.

---

## 🎯 1. Visi & Tujuan Kolaborasi

1. **Akomodasi Preferensi Desain**:
   - **Dynamic Island**: Gaya pil mengambang (*floating capsule*) elegan di bawah bezel atas monitor khas iPhone.
   - **Mac Notch**: Gaya takik menempel rapat di tepi paling atas layar monitor (*top-edge bezel*) dengan kurva sudut khas MacBook Pro.
2. **Pengalaman Pengguna Fleksibel**:
   - Pengguna bebas memilih gaya tampilan lewat menu **Settings > Appearance / Shell Mode** tanpa perlu me-restart aplikasi.
3. **Ekstensibilitas Jangka Panjang (Skinning Engine)**:
   - Membuka jalan agar tampilan bisa dimodifikasi lebih lanjut menggunakan *skin packs* eksternal modular (konsep mirip *Meters & Measures* pada Rainmeter).

---

## 🏛️ 2. Arsitektur Komponen (Pemisahan Logika & Visual)

Agar kita bisa bekerja bersamaan tanpa saling menimpa kode atau terkena *merge conflict* parah di file monolitik, kita memisahkan **Shared Backend & Logic** dari **Presentation Shell**.

```
                           ┌─────────────────────────────────────┐
                           │      Shared Logic & Data Core       │
                           │  - IslandViewModel                  │
                           │  - SpotifyMediaService              │
                           │  - FocusTimerService                │
                           │  - WindowsNotificationService       │
                           │  - SystemMonitorService             │
                           └──────────────────┬──────────────────┘
                                              │ Data Binding
                                              ▼
                           ┌─────────────────────────────────────┐
                           │          MainWindow (Host)          │
                           │   - Topmost, Transparent Overlay    │
                           │   - Shell Template Switcher         │
                           └──────────────┬───────────────┬──────┘
                                          │               │
                    Active: DynamicIsland │               │ Active: MacNotch
                                          ▼               ▼
                      ┌───────────────────────┐       ┌───────────────────────┐
                      │  DynamicIslandShell   │       │     MacNotchShell     │
                      │  - Floating pill      │       │  - Top-pinned notch   │
                      │  - Symmetrical exp.   │       │  - Downward exp.      │
                      │  - Full CornerRadius  │       │  - Concave Mac ears   │
                      └───────────┬───────────┘       └───────────┬───────────┘
                                  │                               │
                                  └───────────────┬───────────────┘
                                                  │ Shared Reusable Widgets
                                                  ▼
                                      ┌───────────────────────┐
                                      │   Views/Components/   │
                                      │   - MediaCardView     │
                                      │   - LyricsView        │
                                      │   - PomodoroView      │
                                      │   - StandbyClockView  │
                                      │   - SystemStatView    │
                                      │   - NotificationView  │
                                      └───────────────────────┘
```

### Aturan Utama:
- **Shared ViewModel**: Semua properti dan perintah (seperti `TrackTitle`, `IsPlaying`, `PlayPauseCommand`, `FormattedTimeRemaining`, `CpuUsagePercentage`) tetap disediakan oleh [`IslandViewModel.cs`](file:///E:/Project/test-dynamicisland/src/ViewModels/IslandViewModel.cs).
- **Zero Business Logic in Shell**: File cangkang UI (`DynamicIslandShell.xaml` dan `MacNotchShell.xaml`) hanya mengatur bentuk border, tata letak, dan animasi transformasi.

---

## 📐 3. Spesifikasi Teknis: Island vs Notch

| Aspek Desain | 🏝️ Dynamic Island Mode | 💻 Mac Notch Mode |
| :--- | :--- | :--- |
| **Penempatan Layar** | Mengambang (*floating*), `Margin="0, 10, 0, 0"` | Rapat ke atas (*pinned to bezel*), `Margin="0, 0, 0, 0"`, `Top: 0` |
| **Geometri Sudut (Idle)** | Rounded simetris (`CornerRadius="21"`) | Sudut atas lurus/cekung, sudut bawah melengkung (`CornerRadius="0, 0, 14, 14"`) |
| **Kurva Telinga (*Ears*)** | Tidak ada (pil mandiri) | Lekukan cekung halus (*concave bezier curves*) di kiri & kanan atas |
| **Arah Animasi Ekspansi** | Mengembang simetris ke samping & sedikit ke atas/bawah | Menjulur ke bawah (*downward pull*) dan melebar ke samping |
| **Drop Shadow** | Bayangan halus mengitari seluruh sisi kapsul | Bayangan hanya jatuh ke arah bawah dan samping (*directional shadow*) |

---

## 🎨 4. Roadmap Menuju Skinning Engine ala Rainmeter

Di WPF, kita tidak perlu repot membuat parser file teks `.ini` dari nol seperti Rainmeter. Kita bisa memanfaatkan **XAML Declarative Power**:

1. **Fase 1 (Saat Ini) — Componentized Shells**:
   - Memecah widget menjadi UserControl mandiri.
   - Menghadirkan opsi toggle di Settings: `ShellMode: [ Dynamic Island | Mac Notch ]`.
2. **Fase 2 — Dynamic Resource & Color Theming**:
   - Memperluas [`ThemeService.cs`](file:///E:/Project/test-dynamicisland/src/Services/ThemeService.cs) agar seluruh style brush, font, dan padding dimuat dari `ResourceDictionary` modular.
3. **Fase 3 — External Skin Packs**:
   - Aplikasi membaca folder `AppData/DynamicIsland/Skins/`.
   - Pengguna bisa menaruh folder skin (misal: `Skins/MinimalCapsule/` atau `Skins/CyberNotch/`) yang berisi file `Skin.xaml` dan `meta.json` untuk kustomisasi total tanpa perlu *compile* ulang aplikasi.

---

## 👥 5. Pembagian Tugas & Workflow Kolaborasi

### Pembagian Peran:
- **Lead Dynamic Island**:
  - Menjaga kehalusan animasi *fluid spring physics* pada kapsul mengambang.
  - Memastikan transisi *morphing* saat notifikasi dan lirik berjalan mulus di mode pil.
- **Lead Mac Notch**:
  - Merancang geometri cangkang Notch (termasuk kurva *concave* di sudut atas yang menyatu dengan tepi monitor).
  - Mengatur animasi ekspansi menjulur ke bawah (*downward dropdown*) dan layout konten saat diperluas.
- **Tugas Bersama**:
  - Mengekstrak blok kode di [`MainWindow.xaml`](file:///E:/Project/test-dynamicisland/src/MainWindow.xaml) ke dalam UserControl komponen reusable di `src/Views/Components/`.
  - Menambahkan selector pengaturan di [`SettingsWindow.xaml`](file:///E:/Project/test-dynamicisland/src/Views/SettingsWindow.xaml) dan [`AppSettings.cs`](file:///E:/Project/test-dynamicisland/src/Models/AppSettings.cs).

---

## 🐙 6. Panduan Lengkap Kolaborasi via GitHub

Agar proses kolaborasi berjalan rapi, transparan, dan terhindar dari konflik kode (*merge conflict*), seluruh anggota tim wajib mengikuti alur kerja (*GitHub Workflow*) berikut:

### 6.1 Model Akses Repository
1. **Direct Collaborator (Rekomendasi untuk Inti Tim)**:
   - Pemilik repo mengundang anggota via **Settings > Collaborators > Add people** di GitHub.
   - Kolaborator dapat langsung melakukan clone dan *push* branch ke repository bersama.
2. **Fork & Pull Request (Untuk Kontributor Luar / Komunitas)**:
   - Lakukan *Fork* repository ke akun pribadi.
   - Lakukan perubahan di repository fork, kemudian buka Pull Request ke repository utama.

---

### 6.2 Standar Penamaan Branch & Pesan Commit

Gunakan format penamaan branch yang jelas berdasarkan jenis pekerjaan:
- `feature/<nama-fitur>` : Penambahan fitur/UI baru (contoh: `feature/mac-notch-shell`, `feature/custom-skins`).
- `fix/<nama-bug>` : Perbaikan bug/glitch (contoh: `fix/shadow-flicker-notch`, `fix/tray-icon-exit`).
- `refactor/<nama-modul>` : Restrukturisasi kode tanpa mengubah fungsionalitas (contoh: `refactor/extract-media-widget`).
- `docs/<topik>` : Pembaruan dokumentasi (contoh: `docs/collab-guide-update`).

**Format Pesan Commit (Conventional Commits):**
```bash
<type>: <deskripsi singkat perubahan>

# Contoh:
feat: implement concave ear curves for Mac Notch shell
fix: resolve lyric panel clipping on smaller screens
refactor: separate MediaCardView into reusable UserControl
docs: add GitHub collaboration workflow guide
```

---

### 6.3 Siklus Alur Kerja Langkah demi Langkah (Step-by-Step)

```
[main branch] ──> [git checkout -b feature/xyz] ──> [Coding & Manual Test]
                                                              │
[Merge PR ke main] <── [Code Review] <── [Open PR] <── [git push origin]
```

#### Langkah 1: Sinkronkan Branch `main` & Buat Branch Baru
Sebelum mulai mengerjakan tugas baru, selalu pastikan branch lokal Anda mendapatkan update terbaru dari `main`:
```bash
# Pindah ke main dan ambil update terbaru
git checkout main
git pull origin main

# Buat branch kerja baru
git checkout -b feature/nama-fitur-kamu
```

#### Langkah 2: Pengerjaan & Pengujian Manual Lokal
- Kerjakan perubahan kode sesuai pembagian peran.
- **Penting**: Jalankan dan uji aplikasi secara manual di komputer Anda (`dotnet run` atau Run via Visual Studio/VS Code) untuk memastikan tidak ada runtime crash atau layout UI yang rusak.
- *Catatan: Jangan mengubah file monolitik utama secara acak jika file tersebut sedang dikerjakan rekan tim.*

#### Langkah 3: Staging & Commit Perubahan
```bash
# Periksa file apa saja yang berubah
git status

# Tambahkan perubahan ke staging area
git add .

# Buat commit dengan pesan yang deskriptif
git commit -m "feat: add initial layout for MacNotchShell"
```

#### Langkah 4: Push Branch ke GitHub
```bash
git push -u origin feature/nama-fitur-kamu
```

#### Langkah 5: Buka Pull Request (PR) di GitHub
1. Masuk ke halaman repository di GitHub. Anda akan melihat notifikasi kuning bertuliskan **"Compare & pull request"**. Klik tombol tersebut.
2. Pastikan target branch tujuan adalah `base: main` dan branch sumber `compare: feature/nama-fitur-kamu`.
3. **Isi Deskripsi PR dengan Jelas**:
   - Jelaskan apa saja yang diubah atau ditambahkan.
   - **Sertakan Screenshot / Video GIF** hasil tampilan UI (karena proyek ini berfokus pada visual desktop Windows).
   - Cantumkan tautan Issue jika ada (contoh: `Resolves #5`).

#### Langkah 6: Code Review & Revisi
- Minta rekan tim mereview PR tersebut (bisa assign di kolom **Reviewers**).
- Jika ada saran perbaikan atau revisi dari rekan tim:
  1. Perbaiki kodenya langsung di lokal pada branch yang sama.
  2. Lakukan `git add` dan `git commit`.
  3. Lakukan `git push origin feature/nama-fitur-kamu`.
  4. Halaman Pull Request di GitHub akan terupdate otomatis.

#### Langkah 7: Penggabungan (Merge) & Pembersihan Branch
1. Setelah disetujui (Approved) dan bebas dari konflik:
   - Pilih opsi **Squash and merge** atau **Rebase and merge** untuk menjaga histori commit tetap rapi.
   - Klik **Confirm Merge**.
2. Hapus branch di GitHub dengan menekan tombol **Delete branch**.
3. Bersihkan branch di komputer lokal Anda:
   ```bash
   git checkout main
   git pull origin main
   git branch -d feature/nama-fitur-kamu
   ```

---

### 6.4 Cara Mengatasi Merge Conflict

Jika branch `main` mengalami pembaruan saat Anda masih mengerjakan branch fitur:
```bash
# 1. Update branch main lokal Anda
git checkout main
git pull origin main

# 2. Pindah kembali ke branch fitur Anda
git checkout feature/nama-fitur-kamu

# 3. Gabungkan perubahan main ke dalam branch Anda
git merge main

# 4. Jika ada konflik:
# Buka file yang berkonflik di editor (VS Code / Visual Studio)
# Pilih bagian kode yang benar (Accept Current / Incoming / Both)
# Simpan file, lalu:
git add <file-yang-dibereskan>
git commit -m "chore: resolve merge conflicts with main"

# 5. Push kembali ke branch Anda
git push origin feature/nama-fitur-kamu
```

---

### 6.5 Pengelolaan Tugas dengan GitHub Issues & Projects

1. **GitHub Issues**:
   - Buat Issue baru setiap kali menemukan bug atau merencanakan modul baru.
   - Berikan label yang sesuai (misal: `enhancement`, `bug`, `ui/ux`, `good first issue`).
2. **GitHub Projects (Kanban Board)**:
   - Gunakan papan **Board View** dengan kolom standar:
     - 📋 **Todo**: Tugas yang belum dikerjakan.
     - 🚧 **In Progress**: Tugas yang sedang aktif dikerjakan oleh kolaborator.
     - 🔍 **In Review**: Tugas yang sudah dibuatkan PR dan menunggu review visual/kode.
     - ✅ **Done**: Tugas yang PR-nya sudah di-merge ke `main`.
   - Hal ini mencegah dua orang mengerjakan bagian kode yang sama secara bersamaan.

---

## 🗂️ 7. Referensi File Kunci

- Pengaturan Aplikasi: [`AppSettings.cs`](file:///E:/Project/test-dynamicisland/src/Models/AppSettings.cs)
- Layanan Pengaturan: [`SettingsService.cs`](file:///E:/Project/test-dynamicisland/src/Services/SettingsService.cs)
- Shared ViewModel: [`IslandViewModel.cs`](file:///E:/Project/test-dynamicisland/src/ViewModels/IslandViewModel.cs)
- Layanan Tema: [`ThemeService.cs`](file:///E:/Project/test-dynamicisland/src/Services/ThemeService.cs)
- Host Utama: [`MainWindow.xaml`](file:///E:/Project/test-dynamicisland/src/MainWindow.xaml) dan [`MainWindow.xaml.cs`](file:///E:/Project/test-dynamicisland/src/MainWindow.xaml.cs)
- Window Pengaturan: [`SettingsWindow.xaml`](file:///E:/Project/test-dynamicisland/src/Views/SettingsWindow.xaml)

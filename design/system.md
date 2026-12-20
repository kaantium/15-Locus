# Tasarım sistemi: Gelen Kutusu (Cam Tezgâhı)

Durum: **kullanıcı onayladı** (I · Tezgâh ve Ayarlar). Görsel referans: `directions/i-ayarlar.html` (`#nolab=1`); `h-` ve `g-` ile çelişirse `i-` geçerlidir. Sürüm sorusu, ilk açılış, boş kutu ve aramalı/çoklu hedef seçici için `h-duzeltmeler.html` geçerli kalır (fiiller ve tuşlar bu belgedeki gibi). Bu belge ile taslak çelişirse sorun. Alttaki taslak aracı şeridi uygulamaya girmez. Ölçüler DIP’tir. İlham: `references.md`.

Onayla gelen kararlar: tema varsayılanı **Açık**; ekleme kısayolu TR `E`, EN `A`; henüz çalışmayan ayarlar **gizli**.

## 1. İlke
- **Sakin yüzey, tek canlı renk.** Yumuşak cam kabuk ve beyaz kartlar; güneş sarısı yalnız "şimdi bakılacak yer"dir: marka işareti, seçili çubuğu, önerilen karar, gerekçe işareti.
- **İmza "Ray":** seçili satırdan dosya kartına, karttan koleksiyona uzanan ince, ışıklı hat. E/F'deki kalın hattın yerini alır.
- Öneri bir cümledir. Gerekçenin numarası önizlemedeki işarette aynen görünür.
- **Yol gösterimi:** ana ekranda kısa (basamak basamak), **onay ekranında ve hedef seçicide tam**; onayda yol hiçbir zaman kısaltılmaz. Çakışma dört yerde işaretlenir: başlık uyarısı, kuyruk satırı ("aynı ad"), hedef kartı, onay ekranı.
- Yüzde gösterilmez. Renk tek başına anlam taşımaz: çizgi deseni, eylem satırının çizimi ve metni de vardır.
- Taşıma (geri taşıma dahil) her zaman onay ister. Projeye ekle, Beklet, Yok say anında uygulanır ve geri alınır.
- **Arayüzde "Bağla" denmez.** Fiiller: *Projeye ekle* (dosya yerinde kalır) ve *Buraya taşı* (yeri değişir, onay ister). Arayüzdeki "proje", veri modelindeki koleksiyondur; `Link` kod ve renk anahtarı adları değişmez.

## 2. Renk anahtarları
`Themes/Light.xaml` ve `Themes/Dark.xaml` aynı anahtarları tanımlar; görünümler yalnız `DynamicResource` kullanır. "%" saydamlıktır (WPF'te ARGB).

| Anahtar | Açık | Koyu | Kullanım |
|---|---|---|---|
| `Brush.Bg` | `#DDE1E7` | `#0C0E12` | pencere zemini (Mica yoksa) |
| `Brush.Glass` | `#FFFFFF %58` | `#FFFFFF %4,5` | pencere kabuğu |
| `Brush.Inset` | `#FFFFFF %55` | `#FFFFFF %3,5` | kuyruk, boş istasyon, geçmiş |
| `Brush.Surface` | `#FFFFFF` | `#1B1E26` | kart |
| `Brush.Selected` | `#FFFFFF` | `#2A2F3C` | seçili kuyruk satırı |
| `Brush.Sunken` | `#F4F5F8` | `#181B23` | yol kutusu, ikincil zemin |
| `Brush.Edge` | `#FFFFFF %95` | `#FFFFFF %9` | cam kenarı (süs) |
| `Brush.Line` | `#1E2432 %11` | `#FFFFFF %9` | ayırıcı (süs) |
| `Brush.Ink` | `#14161B` | `#F1F2F5` | ana metin |
| `Brush.Mute` | `#474C58` | `#ADB2BF` | ikincil metin |
| `Brush.Control` | `#6C7280` | `#777D8C` | denetim kenarlığı |
| `Brush.Sun` | `#F6D44A` | `#F2D14A` | vurgu, önerilen karar, gerekçe |
| `Brush.OnSun` | `#191503` | `#191503` | sarı üstü metin |
| `Brush.Accent` | `#1C4BCC` | `#93ADFF` | taşıma |
| `Brush.OnAccent` | `#FFFFFF` | `#0A0F22` |  |
| `Brush.AccentSoft` | `#E4EBFD` | `#1E2747` | taşıma halesi, yeni yol |
| `Brush.Link` | `#006B61` | `#4BD8C4` | bağlantı |
| `Brush.OnLink` | `#FFFFFF` | `#032420` |  |
| `Brush.LinkSoft` | `#DCF1EE` | `#11302D` | bağlantı zemini |
| `Brush.Danger` | `#AB1029` | `#FF929B` | çakışma |
| `Brush.DangerSoft` | `#FDEAEC` | `#3A171E` | çakışma zemini |
| `Brush.Dock` | `#14161B` | `#05060A` | karar çubuğu, birincil düğme |
| `Brush.OnDock` | `#F4F5F7` | `#F4F5F7` |  |
| `Brush.DockHover` | `#2B2F38` | `#20232C` |  |
| `Brush.Focus` | `#1C4BCC` | `#93ADFF` | klavye odağı (çubukta `Sun`) |
| `Brush.Highlight` | `#E8890A` | `#FFA51F` | gerekçe üzerine gelince çerçeve |

Yüksek karşıtlık (Windows) açıkken sistem renkleri kullanılır; Mica, gölge, hale ve boncuk kapatılır, kartlara 1 kenar verilir.

### Ölçülen kontrast (WCAG 2.x göreli parlaklık formülü, opak zeminler)
| Ön / zemin | Açık | Koyu | Eşik |
|---|---|---|---|
| Ink / Surface | 18,10 | 14,88 | 4,5:1 |
| Ink / Selected | 18,10 | 11,95 | 4,5:1 |
| Mute / Surface | 8,60 | 7,85 | 4,5:1 |
| Mute / Selected | 8,60 | 6,30 | 4,5:1 |
| Mute / Sunken | 7,89 | 8,11 | 4,5:1 |
| Accent / Surface | 7,17 | 7,67 | 4,5:1 |
| Accent / Selected | 7,17 | 6,15 | 4,5:1 |
| Accent / AccentSoft | 6,01 | 6,73 | 4,5:1 |
| OnAccent / Accent | 7,17 | 8,75 | 4,5:1 |
| Link / Surface | 6,41 | 9,46 | 4,5:1 |
| Link / Selected | 6,41 | 7,59 | 4,5:1 |
| Link / LinkSoft | 5,45 | 8,03 | 4,5:1 |
| OnLink / Link | 6,41 | 9,33 | 4,5:1 |
| Danger / Surface | 7,40 | 7,81 | 4,5:1 |
| Danger / DangerSoft | 6,40 | 7,45 | 4,5:1 |
| OnSun / Sun | 12,55 | 12,17 | 4,5:1 |
| OnDock / Dock | 16,59 | 18,57 | 4,5:1 |
| Control / Surface | 4,82 | 4,04 | 3:1 |

Saydam `Glass` üstündeki metnin oranı arkadaki zemine bağlıdır: taslağın en koyu açık zemin köşesinde (`#B6C4E0`) `Mute` 4,90:1. Gerçek Mica üstünde gözle ayrıca denetlenir. `Line` ve `Edge` süs amaçlıdır. Devre dışı öğeler (%34 opaklık) eşiğe tabi değildir.

## 3. Yazı
`Font.Display` = Segoe UI Variable Display, `Font.Ui` = Segoe UI Variable Text (yedek Segoe UI), `Font.Path` = Cascadia Mono (yedek Consolas). Serif kullanılmaz (yalnız örnek belge önizlemelerinde görünür).

| Stil | Aile, boyut, ağırlık | Nerede |
|---|---|---|
| `Text.Hero` | Display 64 (boş kutu), 44 (ilk açılış), 600 | büyük anlar |
| `Text.Title` | Display 30, 600 | durum başlığı; onay başlığı |
| `Text.Station` | Display 26, 600 | koleksiyon adı |
| `Text.Headline` | Display 24, 600 | öneri cümlesi |
| `Text.Body` | Ui 14; satır adı ve düğme 600, 13-14 | genel |
| `Text.Small` | Ui 12 / 11 | ikincil bilgi |
| `Text.Label` | Ui 10, 700, büyük harf | alan adı, hap etiketi |
| `Text.Clock` | Display 22 (son), 14 (öncekiler), 600, eşit genişlikli rakam | geçmiş |
| `Text.Path` | Cascadia Mono 12; istasyonda 11; onayda 14 | yollar |

- Dar pencere (< 1340): Title 22, Headline 19, Station 22. Kısa pencere (< 780): aynı küçülme; geçmişte yalnız son satır, katmanlarda yalnız en üstteki.
- Büyük harf seçili kültürle çevrilir (`ToUpper(culture)`); İ/ı test edilir.

## 4. Yerleşim, boşluk, malzeme
- Ölçek: 4, 8, 12, 16, 24, 40, 56. **Yarıçap:** küçük etiket ve tuş kutusu 4; küçük resim 5; denetim 6; pencere tuşu 7; satır ve eylem satırı 8; satır (kuyruk), önizleme kâğıdı 10; proje kartı, ayar kartı 12; kip pencereleri 14. **Hap düğme yoktur**; yuvarlak yalnız ray düğümleri ve seçenek düğmesi (radio) işaretidir.
- **İç içe kutu yoktur:** pencere kabuğu, kuyruk paneli ve sahne kartı kaldırıldı. Zemin `Bg` → `Bg2` dikey geçişi.
- **Başlık çubuğu (44):** solda 20×20 sarı marka işareti, uygulama adı, `/`, sayfa adı; sağda yalnız pencere tuşları (bkz. 8e).
- **Ray (76; dar 68):** *Bekleyen* (sayı rozetli), *Kararlar*; altta *Ayarlar*. İkon 22 + 11 punto etiket; seçili: `Surface`, gölge, solda 3 kalınlık `Sun` çubuk.
- **Gelen Kutusu sütunları:** kuyruk 288, sahne esnek, karar 320; aralık 48 (hattın yeri). Dar (< 1340): 240 / esnek / 290; aralık 34. Üç sütun aynı üst ve alt çizgiyi paylaşır.
- **Kuyruk:** başında "{n} dosya bekliyor" (27), izlenen konum, dosya başına bir ilerleme çentiği (26×4), varsa çakışma satırı. Satır: küçük resim 64×44 (dar 44×32), ad, durum + saat, "aynı ad" etiketi. Seçili: `Surface`, gölge, sol `Sun` çubuk. Altta tuş yardımı.
- **Sahne:** yukarıdan güç + tür/boyut/saat, başlık cümlesi (32; dar 24; kısa 22); ortada kalan alanda önizleme kâğıdı (640:420, en çok 820) ve hemen altında dosya adı, kısa yol, *Tam yol*; dipte gerekçeler yan yana (dar pencerede alt alta).
- **Karar sütunu:** proje kartları; (iki öneri varsa "E tuşu iki projeye birden ekler"); *Başka hedef…*; "Şimdilik karar vermeden" altında *Beklet*, *Yok say*; dipte geçmiş (son üç, *Geri al*).
- **Proje kartı:** ad, "önerilen"/"olabilir", dosya sayısı, iki eylem satırı. Önerilen kart: `Surface`, 1,5 `Accent`/`Link` kenar, derin gölge, ana eylem `Sun`. Olası: kesik `Control` kenar. Diğer: 1 `Line` kenar. Önerilmeyen satırlar ince (kenarsız, açıklamasız, 34 yükseklik).
- **Eylem satırı:** 48×34 çizim + başlık + açıklama + tuş. *Buraya taşı* başlığında küçük "onay ister"; açıklama "Yeni yeri: …". *Projeye ekle* açıklaması "Dosya yerinde kalır: …". Zaten ekliyse tek satır "Bu projede görünüyor".
- En küçük pencere 1100 × 720.

**Malzeme ve derinlik:** pencere Mica (`DWMWA_SYSTEMBACKDROP_TYPE = 2`), yoksa düz `Bg`. Önizleme kâğıdının arkasında `RadialGradientBrush` ışık (açık: beyaz %95; koyu: `#788CD2` %16). Gölge iki düzey: kart (Blur 24, Depth 10, Opacity 0,3) ve kâğıt (Blur 70, Depth 34, Opacity 0,4; koyu 0,85); ayrı arka `Border` üzerinde. WPF'te harf aralığı ve `text-wrap: balance` yoktur, taklit edilmez.

## 5. İkonlar
24 × 24 kutu, dolgu yok, çizgi 1,7, uçlar ve birleşimler yuvarlak, renk metinden. Boyut 16-22. `Path.Data`:

| Anahtar | Anlam | Geometri |
|---|---|---|
| `Icon.Move` | Taşı | `M4 12h13M12 6l6 6-6 6 M21 5v14` |
| `Icon.Link` | bağlantı (proje) | `M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1.2 1.2 M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1.2-1.2` |
| `Icon.Hold` | Beklet | `M3.5,12a8.5,8.5 0 1 0 17,0a8.5,8.5 0 1 0 -17,0 M12 7v5l3.5 2` |
| `Icon.Ignore` | Yok say | `M3.5,12a8.5,8.5 0 1 0 17,0a8.5,8.5 0 1 0 -17,0 M6 6l12 12` |
| `Icon.File` | dosya | `M6 3h8l5 5v13H6z M14 3v5h5` |
| `Icon.Folder` | klasör | `M3 6h6l2 2.5h10V19H3z` |
| `Icon.Stack` | koleksiyon | `M12 4l9 4.5-9 4.5-9-4.5z M3 13l9 4.5 9-4.5` |
| `Icon.Inbox` | kutu | `M4 4h16l1 10v6H3v-6z M3 14h5l1.5 2.5h5L16 14h5` |
| `Icon.Sun` | açık temaya geç | `M8,12a4,4 0 1 0 8,0a4,4 0 1 0 -8,0 M12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M19 5l-2 2M7 17l-2 2` |
| `Icon.Moon` | koyu temaya geç | `M20 14.5A8.5 8.5 0 0 1 9.500 4a8.500 8.500 0 1 0 10.500 10.500z` |
| `Icon.Warn` | uyarı/çakışma | `M12 3.500L22 20H2z M12 10v4.500M12 17.400v.100` |
| `Icon.Check` | sorun yok | `M4 12.500l5 5L20 6.500` |
| `Icon.Down` | eski→yeni (onayda -90° döner) | `M12 4v15M6 13l6 6 6-6` |
| `Icon.Git` | Git deposundaki dosya | `M3.5,6a2.5,2.5 0 1 0 5,0a2.5,2.5 0 1 0 -5,0 M3.5,18a2.5,2.5 0 1 0 5,0a2.5,2.5 0 1 0 -5,0 M15.5,9a2.5,2.5 0 1 0 5,0a2.5,2.5 0 1 0 -5,0 M6 8.500v7M18 11.500c0 4-6 3-10 5` |

**Çift ton:** çizginin altında aynı renkten %16 opak dolgu `Path`; çizgi 1,6. Ayarlar, görünüm, hareket, kilit, klavye, bilgi ikonlarının ve eylem çizimlerinin geometrisi taslaktaki `I` ve `PIC` nesnelerindedir.
- *Buraya taşı* çizimi: solda kesik çizgili boş yer, ok, sağda dolu dosya (`Accent`).
- *Projeye ekle* çizimi: solda dolu dosya, kesik ip, sağda katman yığını (`Link`).

İkon tek başına düğmeyse `AutomationProperties.Name` zorunlu.

## 6. Ray (imza)
Gövdenin üstünde, fare olaylarını yutmayan tek `Canvas`. `Path` + `BezierSegment`; denetim noktaları yatayda %55 içeride. Konumlar `TransformToVisual` ile ölçülür; boyut, dil, seçim, kaydırma değişince yeniden hesaplanır.

| Parça | Renk | Kalınlık | Desen | Ek |
|---|---|---|---|---|
| Satır → dosya kartı | `Ink` | 2 | düz | |
| Taşıma | `Accent` | 2,5 | düz | altında 11 kalınlık, %16 aynı renk; boncuk |
| Bağlantı | `Link` | 2,5 | `StrokeDashArray` 3,2 2,4 | altında %16; boncuk |
| Belirsiz / hedef yok | `Control` | 2 | noktalı (0,1 3,5; yuvarlak uç) | boncuk yok |

Uçlar: satır → önizleme kâğıdının sol kenarı; kâğıdın sağ kenarı → proje kartının sol kenarı (üstten 28). Uç noktaları 8 çap; hedefte dolu. Hat üzerinde fiil etiketi ve akan boncuk yoktur (anlamı kart ve eylem satırı taşır). İkiden çok koleksiyon çözülmedi (bkz. açık kararlar).

## 7. Hareket ve etkileşim
| Ne | Süre | Ayrıntı |
|---|---|---|
| Rayın çizilmesi (satır ve taşıma parçaları) | 700 ms | cubic 0.4, 0, 0.2, 1 |
| Önizlemenin yukarıdan açılması | 420 ms | `Clip` animasyonu |
| Karar sonrası küçük resmin hat boyunca akması | 520 ms | `MatrixAnimationUsingPath`; iki hedefte iki kopya. Eklemede kâğıt yerinde durur; taşımada solar |
| Seçili satırın yükselmesi | 220 ms | hafif yaylı |
| Karar düğmesine basma | 120 ms | %95 ölçek |
| Katmana yeni dosya inmesi | 500 ms | yukarıdan, hafif yaylı |
| Eylemin üzerine gelince | 250-350 ms | Taşı: kâğıt 18 sağa, 8 yukarı, eski yerde kesik çerçeve, alt etiket "… konumundan ayrılır"; Ekle: kâğıt kımıldamaz, "Dosya … konumunda kalır", ip akar; Yok say: gri, %35 |

`SystemParameters.ClientAreaAnimation` kapalıysa tüm süreler 0 ve akış atlanır.

### Art arda karar
- Karar uygulanır, sıradaki bekleyen dosya seçilir. Akış sürerken yeni karar alınmaz.
- Basılı tutulan tuş tekrar etmez; geçişten sonraki 350 ms boyunca karar tuşları yok sayılır (görülmemiş dosyaya karar verilmesin).
- Geri al: `Z` veya `Ctrl+Z`, ya da makbuzdaki düğme; son karardan geriye doğru. Makbuz süreyle kaybolmaz.
- **Taşımayı geri almak da taşımadır:** ters yönlü onay ekranı açılır ("Geri taşı", varsayılan Vazgeç). Yol dolmuş veya dosya değişmişse geri alınmaz (plan, veri güvenliği 4).

### Sürükle-bırak
Sürüklenen: önizleme veya kuyruktaki herhangi bir satır (satır seçilir). 8 birimden az hareket tıklama sayılır.

| Aşama | Görünen |
|---|---|
| Kaldırma | 176 genişliğinde kart (küçük önizleme + ad), 3° eğik; kâğıt %20, kesik çerçeve |
| Taşıma | Hat seçili satırdan karta bağlıdır. **Bırakma alanları eylem satırlarının kendisidir**; ayrı alan açılmaz |
| Üzerinde | Satır %103, 3 kalınlık `Accent`/`Link` kenar; kâğıtta aynı sonuç etiketi (bırakmadan önce ne olacağı) |
| Bırakma | Ekle: hemen uygulanır, geri alınabilir. Taşı: onay ekranı; onaysız hiçbir şey taşınmaz |
| Vazgeçme | Esc, satır dışına bırakma veya pencere odağının gitmesi: hiçbir şey değişmez |

- Sürüklerken Esc dışındaki tuşlar yok sayılır.
- Fare kullanmadan aynı iş eylem satırları ve karar tuşlarıyla yapılır.
- WPF: fare yakalama + `Adorner`.

### Küçük resimler
- Kuyrukta ve koleksiyon katmanlarında. Üretilemezse tür ikonu gösterilir. Yalnız bellekte tutulur; içerik günlüğe yazılmaz.

## 8. Bileşen durumları
| Bileşen | Normal | Üzerinde | Basılı | Odak | Seçili / açık | Devre dışı |
|---|---|---|---|---|---|---|
| Düğme (ikincil) | 1 `Control` kenar, `Surface`; yükseklik 36, küçük 30 | `AccentSoft` | 1 aşağı | 2 `Focus` | - | %34 |
| Düğme (önerilen) | `Sun`/`OnSun` | %7 parlak | 1 aşağı | 2 `Focus` | - | önerilen olamaz |
| Ray düğmesi | saydam | `Surface` | - | 2 `Focus` | `Surface`, gölge, sol `Sun` çubuk | - |
| Kuyruk satırı | saydam | `Edge` | - | 2 `Focus` | `Selected`, gölge, sol `Sun` çubuk | - |
| Eylem satırı | 1 `Line` iç kenar | kenar `Accent`/`Link`, zemin `AccentSoft`/`LinkSoft` | %98,5 | 2 `Focus` | ana: `Sun`/`OnSun`; ekli: `LinkSoft` + `Link` kenar | - |
| Vazgeç | `Dock`/`OnDock` | aynı | - | 2 `Focus`, 3 dışarıda | açılışta odaklı | - |
| Onayda Taşı | 1 `Control` kenar | `Sunken` | - | 2 `Focus` | - | %35 (çakışma) |
| Seçici satırı | saydam | - | - | etkin satır `AccentSoft` + 2 `Focus` | onay kutusu dolu `Link` | %45 |
| Anahtar | 40×22, yarıçap 6, kenar `Control`, topuz 14 | - | - | 2 `Focus` | zemin `Link`, topuz `OnLink` sağda | %40 |
| Gerekçe | - | `Sunken`, önizlemede 3 `Highlight` çerçeve | - | üzerindeyle aynı | - | - |

### 8a. Hedefte karar
- Önerilen eylem sarıdır: taşımada o kartın *Buraya taşı*, eklemede ilgili kart(lar)ın *Projeye ekle*, beklet önerisinde *Beklet*.
- *Buraya taşı* önerilen kartta önerilen alt klasöre, diğer kartta o projenin klasörüne plan açar. **Her zaman onay ekranı.**
- Git deposundaki dosyada *Buraya taşı* yoktur; "Git deposundaki dosya taşınmaz" notu görünür.
- Taşınmış dosyada karar düğmeleri gizlenir.
- Sürüm sorusu ve otomatik aktarımda (Dilim 2) sütunun üstünde o yanıtlar durur; Beklet/Yok say ve *Başka hedef* görünmez.

### 8b. Ayarlar sayfası
- Raydaki *Ayarlar* veya `Ctrl+,`; Gelen Kutusu'nun yerine tam sayfa. `Esc` veya *Gelen Kutusu’na dön* geri döner. **Dil ve tema yalnız buradadır.**
- Solda bölüm listesi (256; dar 200), sağda en çok 880 genişlikte kayan bölümler. Liste tıklayınca o bölüme kayar, kaydırınca seçili bölümü izler.
- **Tema:** üç küçük pencere görseli (seçenek düğmeli): *Windows’u izle* (altında geçerli tema), *Açık*, *Koyu*. **Varsayılan Açık.**
- **Dil:** satır listesi: *Windows’u izle*, *Türkçe*, *English*; her satırda tarih ve boyut biçimi örneği. Varsayılan *Windows’u izle*. Dil adları çevrilmez.
- Seçim hemen uygulanır ve kalıcıdır (yeniden başlatmada korunur).
- **Hareket:** *Windows’u izle* (varsayılan) / *Azalt*. Windows'ta animasyon kapalıysa her durumda kapalı.
- **Çalışmayan ayar gösterilmez**; devre dışı satır veya "Dilim n" etiketi uygulamaya girmez. Boş kalan bölüm listede de yer almaz.

| Bölüm | Uygulamada ne zaman görünür |
|---|---|
| Görünüm ve dil, Hareket | Dilim 1 |
| İzlenen klasörler | Dilim 1: yalnız geçerli klasör (salt okunur). Ekleme ve mevcutları alma Dilim 2 |
| Hariç tutulanlar | Dilim 1: yerleşik kurallar ("Her zaman"). Kullanıcı kuralları Dilim 2 |
| Projeler ve ipuçları | Dilim 3 |
| Dosya güncellenince | Dilim 2 (bkz. 10) |
| Gizlilik ve indeks | Dilim 1: üç kilitli güvence. OCR ve indeks temizleme Dilim 3 |
| Kısayollar, Hakkında | Dilim 1 |

Dilim dağılımı `docs/plan.md`'ye göre öneridir.

### 8e. Pencere tuşları
- Tıklama alanı 44×44 (kapatınki pencere köşesine kadar), görünen kare 34×28, yarıçap 7. İkon 12, çizgi 1,25, yuvarlak uç.
- Üzerinde: `Surface` + 1 `Line` + gölge; küçült çizgisi 2 iner, büyüt karesi %114. Kapat: `#E5484D` → `#B91C32` geçişi, beyaz çarpı 90° döner.
- Basılı: `Sunken`, iç gölge, %93 (kapat `#93142A`). Pencere arka planda: ikon `Mute`, %55.
- Büyütülmüşken "önceki boyut" ikonu. Süre 140-200 ms; hareket azaltmada anlık. Yüksek karşıtlıkta sistem renkleri.
- **WPF:** `WindowChrome`. Windows 11 yaslama menüsü için büyüt tuşu `WM_NCHITTEST`'te `HTMAXBUTTON` döndürür; o tuşun üzerinde/basılı/tıklama durumu `WM_NCMOUSEMOVE`, `WM_NCLBUTTONDOWN/UP`, `WM_NCMOUSELEAVE` ile elle yönetilir.

### 8c. Uzun ad ve yol
- Kuyrukta uzun ad **ortadan** kısalır (baş + … + son ek ve uzantı); tam ad ipucunda ve ekran okuyucu adında. Seçili satırda tam ad, `_` ve `-` sonrasında kırılır.
- Kısa yol: bilinen kökten sonrası basamaklarla (`Masaüstü › klasör › klasör`, `Projeler › Atlas › Notlar`); bilinen kök yoksa tam yol basamaklanır. Hedefte değişen basamaklar `Sun` zeminlidir.
- *Tam yol* düğmesi aynı yerde eksiksiz yolu açar (yalnız `\` sonrasında satır kırılır); ipucunda da tam yol vardır.
- Onayda tam yol: klasör satırı (değişen bölüm işaretli), altında kesik ayırıcı ve ayrı satırda dosya adı.

### 8d. Kendi hedefini seçme
- *Başka hedef…* (`S`; EN `C`): kipli pencere, odak arama kutusunda; arama yazdıkça süzer.
- *Projeye ekle*: onay kutulu satırlar; Boşluk birden çok işaretler, Enter veya *Ekle (n)* uygular. Dosya yerinde kalır.
- *Klasöre taşı*: proje klasörleri, onaylanmış hedefler (tam yollarıyla), *Klasör seç…* (`Ctrl+O`, `Microsoft.Win32.OpenFolderDialog`). Seçim **her zaman onay ekranını açar**.
- ↑/↓ gezer, Esc kapatır ve odak düğmeye döner, Tab pencere içinde kalır. Git deposundaki dosyada taşıma bölümü kapalıdır (`PickGit`).
- **Core:** elle seçilen her klasör için aynı plan denetimi (çakışma, hedef değişti, erişim) yapılır.

- Karar verilen satır kuyruktan çıkar; *Kararlar* görünümünde adı üstü çizilidir. Taşınan dosyada tüm kararlar kapanır.
- Proje yoksa eylem satırı yoktur.

### Klavye
- ↑/↓ görünen kuyrukta gezer. Z geri alır. TR: T, E (ekle), K, Y, S (başka hedef). EN: M, A (ekle), H, I, C. `Ctrl+,` Ayarlar. Kapalı kararın tuşu etkisizdir. Sürüm sorusunda harf tuşu yoktur.
- Onayda: odak Vazgeç'te açılır; `Vazgeç` hem `IsDefault` hem `IsCancel`; Esc kapatır; Tab pencere içinde döner; Taşı'nın kısayolu yoktur. Kapanınca odak onayı açan düğmeye döner.

## 9. Onay ekranı
Sıra: başlık, ad ve boyut; `Eski yol` kutusu → düğüm → `Yeni yol` kutusu; sonuç şeridi; alt satırda Vazgeç, Taşı. Yolda eskisinden farklı klasör bölümü `Sun` zeminle işaretlenir; klasör ve dosya adı ayrı satırlardadır. Çakışmada: düğüm yuvarlak köşeli kare uyarıya döner, hattın yeni yarısı söner, yeni yol kutusu ve şerit `Danger`, iki dosyanın boyut ve tarihi yazılır, Taşı kapalıdır. Yeniden adlandırma veya üzerine yazma seçeneği yoktur.

Dilim 1'de gerçek taşıma yok: bu ekran yalnız planı gösterir. Taşı düğmesinin Dilim 1'de kapalı mı olacağı **açık karar** (ana oturum).

**Hedef klasör değişti (`TargetFolderChanged`):** önizlemeden sonra hedef klasör veya klasör bağlantısı (junction) değiştiyse engelleyici hatadır. Çakışmayla aynı görünüm: `Danger` üst çizgi, kare uyarı düğümü, sönük yeni yarım hat; yeni yol kutusunun etiketi `PreviewedPath` olur; şerit `TargetChanged` + `TargetChangedNote`; Taşı kapalı, odak Vazgeç'e döner; ekran okuyucuya uyarı olarak duyurulur (`AutomationProperties.LiveSetting="Assertive"`). Kendiliğinden yeniden denenmez: kullanıcı kapatıp planı yeniden açar, plan baştan hesaplanır. Geri taşımada da aynıdır. Taslakta `Meridyen_renk_paleti.png` → Taşı → onayla ile görülür.

## 10. Bağlı dosyanın yeni hali (Dilim 2; yalnız tasarım)
**Ne zaman sorulur:** bir koleksiyona bağlı dosya kaydedilip yenisiyle değiştiğinde ve sorulmadan aktarma kapalıyken. Bildirim yok; Gelen Kutusu'nda bir satırdır. Aynı dosya için yanıtlanmamış tek soru olur; yeni kayıtlar onu günceller.

**Yanıtlar:**
- *Evet, yeni hali:* bağlar yeni hale geçer. Dosya taşınmaz, silinmez, değiştirilmez.
- *Hayır, ayrı dosya:* yeni dosya sıradan bir Gelen Kutusu kaydı olur; eski kayıt ve bağları kalır, dosyası yoksa "bulunamadı" görünür.
- *Sonra sor:* hiçbir şey değişmez.
- Hiçbir yanıt varsayılan değildir (Enter kendiliğinden onaylamaz).

**Sormadan aktarma:** varsayılan kapalı. İki kapsam:
- *Klasör:* o klasördeki dosyanın tüm bağları aktarılır (alt klasörler dahil değil).
- *Koleksiyon:* yalnız o koleksiyonun bağı aktarılır; diğer koleksiyonlar için yine sorulur.
- Açmak, bekleyen soruyu yanıtlamaz; sonraki değişiklikten itibaren geçerlidir.
- Yalnız tek ve açık aday varsa uygulanır (aynı klasör, aynı ad). Kuşku varsa sorulur.
- Aktarma sessiz kalmaz: satır "Otomatik aktarıldı" olarak görünür, *Geri al* bağları eski kayda döndürür ve soruyu açar.

Taslaktaki anahtarlar soru ekranında (koleksiyonunki istasyonda) durur. Koleksiyon ekranındaki ve klasör ayarlarındaki yerleri o ekranlar tasarlanınca eklenecek.

**Core'dan beklenen (cümle değil kod):** durum (`Ask`, `AutoCarried`), eski kayıt (boyut, tarih), yeni dosya, bağlı koleksiyonlar, aktarmayı sağlayan kapsam.

## 10a. İlk açılış ve boş kutu
- **İlk açılış:** büyük cümle, izlenecek konum (ilk öneri Masaüstü; yol Windows'tan okunur), "mevcut dosyaları da al" (varsayılan kapalı), *İzlemeye başla*, *Başka klasör seç*, üç güvence satırı. Sağda dosya kartlarından koleksiyonlara ray çizimi (süs; ekran okuyucudan gizli).
- **Boş kutu:** "Kutu boş.", dört sayı kutusu (taşındı, bağlandı, bekliyor, yok sayıldı), koleksiyon sayıları, *Karar verilenleri göster*. "Taslağı baştan başlat" uygulamaya girmez.

## 10b. Kararlar ve açık noktalar
**Kullanıcı seçti:** hedefte karar; dil/tema Ayarlar sayfasında; tema varsayılanı Açık; ekleme tuşu `E`/`A`; çalışmayan ayarlar gizli; ana ekranda kısa yol, onayda tam. Kullanıcı ayrıca öneri dışında hedef seçmeyi ve geri almayı istedi.

**Açık:**
- İkiden çok koleksiyonda sütun ve hat: öneri, hedefler + en son kullanılanlar, kalanı seçiciden.
- Git deposundaki dosya elle de taşınamaz (planla uyumlu tutuldu); kullanıcıya sorulacak.
- "Windows açılışında başlat" planda yok, eklenmedi.
- Koleksiyon kartındaki son dosyalar ve başlık sayı bandı onaylanan taslakta yoktur.

## 11. Arayüz metinleri
Metinler kaynak dosyasından gelir. `{0} / {1}` sayılardır. `{0}`, `{1}` yer tutucudur; cümlede koleksiyon/klasör adı vurgulu `Run` olarak basılır (`TextBlock` + `Inline`). Türkçe kalıplar ada ek gelmeyecek biçimde yazılmıştır. `MockNote`, `Slice2`, `Replay` ve `ZReset` yalnız taslak içindir, uygulamaya girmez.

| Anahtar | TR | EN |
|---|---|---|
| `Inbox` | Gelen Kutusu | Inbox |
| `Today` | Bugün | Today |
| `Yesterday` | Dün | Yesterday |
| `Strong` | Güçlü öneri | Strong |
| `Unsure` | Belirsiz | Uncertain |
| `None` | Eşleşme yok | No match |
| `Move` | Taşı | Move |
| `Link` | Projeye ekle | Add to project |
| `Hold` | Beklet | Hold |
| `Ignore` | Yok say | Ignore |
| `Moved` | Taşındı | Moved |
| `Linked` | Projeye eklendi | Added to project |
| `Held` | Bekletildi | On hold |
| `Ignored` | Yok sayıldı | Ignored |
| `Current` | Şu anki yol | Current path |
| `Target` | Önerilen hedef | Suggested target |
| `Why` | Gerekçe | Why |
| `NoTarget` | Hedef önerilmiyor | No target suggested |
| `Stays` | Dosya yerinde kalır | The file stays where it is |
| `Collection` | Koleksiyon | Collection |
| `Candidates` | Olası projeler | Possible projects |
| `OldPath` | Eski yol | Old path |
| `NewPath` | Yeni yol | New path |
| `ConfirmTitle` | Taşımayı onayla | Confirm move |
| `Cancel` | Vazgeç | Cancel |
| `ConfirmMove` | Taşı | Move |
| `NoClash` | Hedefte aynı adlı dosya yok | No file with the same name at the target |
| `Clash` | Aynı adlı dosya zaten var | A file with this name already exists |
| `ClashNote` | Taşıma durduruldu. Hiçbir dosyanın üzerine yazılmaz. | Move stopped. No file is ever overwritten. |
| `Existing` | Hedefteki dosya | File at target |
| `Incoming` | Taşınacak dosya | File being moved |
| `Recheck` | Taşımadan hemen önce yeniden kontrol edilir. | Checked again right before moving. |
| `MockNote` | Taslak: gerçek dosya taşınmaz. | Mockup: no real file is moved. |
| `RecHold` | Beklet: projeyi ayıran bir ipucu yok. | Hold: nothing tells the projects apart. |
| `MoveOff` | Hedef olmadığı için taşınamaz. | Cannot move without a target. |
| `Theme` | Koyu / açık tema | Dark / light theme |
| `Lang` | Dil: English | Language: Türkçe |
| `HeadMove` | Bu dosyanın yeri {0} klasörü gibi görünüyor. | This file seems to belong in {0}. |
| `HeadLink2` | Yerinde kalsın; {0} ve {1} projelerine eklensin. | Leave it in place and add it to {0} and {1}. |
| `HeadLink1` | Yerinde kalsın; {0} projesine eklensin. | Leave it in place and add it to project {0}. |
| `HeadUnsure` | {0} mı, {1} mi? Henüz belli değil; bekletmek daha doğru. | {0} or {1}? Not clear yet; better to hold it. |
| `HeadNone` | Bu dosya için bir yer önermiyorum. | I have no place to suggest for this file. |
| `HeadVersion` | Bu, eski dosyanın yeni hali mi? | Is this the new version of the old file? |
| `HeadAuto` | Bağlar yeni hale sormadan aktarıldı. | Links were carried over to the new version without asking. |
| `Version` | Yeni hali mi? | New version? |
| `VersionKicker` | Bağlı dosya değişti | A linked file changed |
| `AutoKicker` | Otomatik aktarım | Automatic carry-over |
| `Slice2` | Taslak · Dilim 2 | Draft · Slice 2 |
| `VerYes` | Evet, yeni hali | Yes, new version |
| `VerNo` | Hayır, ayrı dosya | No, separate file |
| `VerLater` | Sonra sor | Ask later |
| `Relinked` | Bağlar aktarıldı | Links carried over |
| `Separate` | Ayrı dosya | Separate file |
| `AutoDone` | Otomatik aktarıldı | Carried over |
| `Undo` | Geri al | Undo |
| `AutoOff` | Bu klasörde sormaya dön | Ask again in this folder |
| `NewVersion` | Yeni hali | New version |
| `OldVersion` | Eski hali (uygulamadaki kayıt) | Old version (app record) |
| `OldGone` | Eski içerik diskte yok; uygulama yalnız kaydını tutuyor. | The old content is no longer on disk; the app only keeps its record. |
| `WillMove` | Onaylarsanız bağ yeni hale geçer. | If you confirm, the link moves to the new version. |
| `DidMove` | Bağ artık yeni hali gösteriyor. | The link now points to the new version. |
| `AutoFolder` | {0} klasöründe sormadan aktar | Carry over without asking in folder {0} |
| `AutoColl` | Bu koleksiyonda sormadan aktar | Carry over without asking in this collection |
| `AutoNote` | Sonraki değişiklikte geçerli olur. Yalnız bağları etkiler, dosya taşımaz. | Applies from the next change. Affects links only, never moves files. |
| `LinkOnly` | Projeye eklenir, dosya taşınmaz. | Added to the project; the file does not move. |
| `Of` | {0} / {1} karar verildi | {0} of {1} decided |
| `QueueDone` | Karar verilenler ({0}) | Decided ({0}) |
| `QueueBack` | Bekleyenlere dön | Back to pending |
| `Replay` | İlk açılışı göster | Show first run |
| `Count` | dosya | files |
| `WillLink` | Projeye eklenir, yerinde kalır | Will be added, stays in place |
| `WillMoveTo` | Taşınır (onay ister) | Moves (asks first) |
| `LinkHere` | Projeye ekle | Add to project |
| `DropLink` | Bırak: ekle, yerinde kalır | Drop: add, stays in place |
| `DropMove` | Bırak: taşı (onay ister) | Drop: move (asks first) |
| `DragHint` | Bir eylemin üzerine sürükleyin | Drag onto an action |
| `MaybeHere` | Olabilir; emin değil | Possible; not sure |
| `Nowhere` | Dosya kutuda kalır. İsterseniz bir projeye ekleyin. | The file stays in the inbox. Add it to a project if you like. |
| `UndoKey` | Geri al | Undo |
| `UndoMoveTitle` | Geri taşımayı onayla | Confirm moving back |
| `UndoMoveBtn` | Geri taşı | Move back |
| `NothingYet` | Kararınız burada görünür; Z ile geri alınır. | Your decision shows here; press Z to undo. |
| `KeysHelp` | gezin | navigate |
| `KeysUndo` | geri al | undo |
| `ZeroTitle` | Kutu boş. | Inbox clear. |
| `ZeroBody` | Her dosya için kararınız alındı. Yenisi gelince burada görünür. | You have decided on every file. New ones will show up here. |
| `ZMoved` | taşındı | moved |
| `ZLinked` | projeye eklendi | added to projects |
| `ZHeld` | bekliyor | on hold |
| `ZIgnored` | yok sayıldı | ignored |
| `ZShow` | Karar verilenleri göster | Show decided files |
| `ZReset` | Taslağı baştan başlat | Restart the mockup |
| `FirstTitle` | Dosyalarınızı her zamanki gibi bırakın. | Drop your files the way you always do. |
| `FirstBody` | Neyin nereye ait olabileceğini gösterelim; kararı siz verin. | We show where each one may belong; you decide. |
| `FirstDesk` | Masaüstü | Desktop |
| `FirstImport` | Şu an duran dosyaları da kutuya al | Also bring in the files already there |
| `FirstGo` | İzlemeye başla | Start watching |
| `FirstOther` | Başka klasör seç | Choose another folder |
| `Vow1` | Onayınız olmadan taşınmaz | Nothing moves without your OK |
| `Vow2` | Üzerine yazılmaz | Nothing is overwritten |
| `Vow3` | İçerik dışarı gönderilmez | Content never leaves this PC |
| `ReadOnly` | Salt okundu, çalıştırılmadı | Read only, never run |
| `TargetChanged` | Hedef klasör değişti | The target folder changed |
| `TargetChangedNote` | Önizlemeden sonra hedef klasör ya da klasör bağlantısı (junction) değişti. Hiçbir dosya taşınmadı. Vazgeçip planı yeniden açın. | After this preview, the target folder or a folder link (junction) changed. Nothing was moved. Cancel and open the plan again. |
| `PreviewedPath` | Önizlenen yeni yol (artık geçerli değil) | Previewed new path (no longer valid) |
| `ResLink` | Bırakınca {0} projesine eklenir; dosya yerinde kalır. | Drop to add it to {0}; the file stays where it is. |
| `ResMove` | Bırakınca onay ekranı açılır; onaylamadan taşınmaz. | Drop to open the confirmation; nothing moves until you approve. |
| `ResNone` | Bir koleksiyonun üzerine götürün. | Carry it over a collection. |
| `EscHint` | Esc: vazgeç | Esc: cancel |
| `InSession` | Bu oturumda eklenenler | Added in this session |

### Cam Tezgâhı ile eklenenler
| Anahtar | TR | EN |
|---|---|---|
| `WaitOne` | 1 dosya kararınızı bekliyor | 1 file is waiting for you |
| `WaitMany` | {0} dosya kararınızı bekliyor | {0} files are waiting for you |
| `WatchingAt` | İzlenen konum | Watching |
| `ClashAttn` | {0} dosyada aynı ad var | {0} with a name clash |
| `ClashAttnSub` | Üzerine yazılmaz; taşıma durur. | Nothing is overwritten; the move stops. |
| `ChipStrong` | güçlü öneri | strong |
| `ChipUnsure` | belirsiz veya eşleşmesiz | uncertain or unmatched |
| `ChipDone` | karar verildi | decided |
| `RailPending` | Bekleyen | Pending |
| `RailDone` | Kararlar | Decided |
| `RailFirst` | İlk açılış | First run |
| `SameName` | aynı ad | name clash |
| `History` | Geçmiş | History |
| `RecentIn` | Bu koleksiyondaki son dosyalar | Latest files in this collection |

`QueueDone`, `QueueBack`, `Of`, `InSession` bu yönde kullanılmaz.

### Seçimle eklenenler
| Anahtar | TR | EN |
|---|---|---|
| `LangLabel` | Dil | Language |
| `ThemeLabel` | Tema | Theme |
| `FollowWindows` | Windows’u izle | Follow Windows |
| `Light` | Açık | Light |
| `Dark` | Koyu | Dark |
| `MoveHere` | Buraya taşı | Move here |
| `OtherTarget` | Başka hedef… | Other target… |
| `PickTitle` | Hedefi siz seçin | Choose the target yourself |
| `PickSearch` | Koleksiyon veya klasör ara | Search collections or folders |
| `PickLink` | Projeye ekle · dosya yerinde kalır | Add to a project · the file stays put |
| `PickMove` | Klasöre taşı · önce onay ekranı açılır | Move to a folder · a confirmation opens first |
| `PickBrowse` | Klasör seç… | Choose a folder… |
| `PickBrowseSub` | Windows klasör penceresi açılır | Opens the Windows folder dialog |
| `PickApply` | Ekle ({0}) | Add ({0}) |
| `PickKeys` | ↑↓ gez · Boşluk işaretle · Enter seç · Esc kapat | ↑↓ move · Space tick · Enter choose · Esc close |
| `PickNone` | Eşleşen hedef yok. | No matching target. |
| `PickGit` | Git deposundaki dosya taşınmaz; projeye ekleyebilirsiniz. | A file inside a Git repository is not moved; you can add it to a project. |
| `AlreadyLinked` | zaten projede | already added |
| `ProjectFolder` | proje klasörü | project folder |
| `ApprovedFolder` | onayladığınız hedef | approved target |
| `FullPath` | Tam yol | Full path |
| `HidePath` | Tam yolu gizle | Hide full path |

`Theme`, `Lang`, `Target`, `ChipStrong`, `ChipUnsure`, `ChipDone` ve `RailFirst` kullanılmaz.

### Tezgâh ve Ayarlar ile eklenenler
| Anahtar | TR | EN |
|---|---|---|
| `FilesWait1` | 1 dosya bekliyor | 1 file waiting |
| `FilesWaitN` | {0} dosya bekliyor | {0} files waiting |
| `WatchingName` | {0} izleniyor | Watching {0} |
| `MoveSuggested` | Taşıma önerisi | Move suggested |
| `AddSuggested` | Projeye ekleme önerisi | Add to project suggested |
| `AsksFirst` | onay ister | asks first |
| `NewPlace` | Yeni yeri: {0} | New place: {0} |
| `StaysAt` | Dosya yerinde kalır: {0} | File stays where it is: {0} |
| `InProject` | Bu projede görünüyor | Shown in this project |
| `StampAdd` | Dosya {0} konumunda kalır | The file stays in {0} |
| `StampMove` | {0} konumundan ayrılır; önce onay istenir | Leaves {0}; asks you first |
| `Suggested` | önerilen | suggested |
| `Possible` | olabilir | possible |
| `AddBoth` | {0} tuşu iki projeye birden ekler. | Press {0} to add to both projects. |
| `ForNow` | Şimdilik karar vermeden | Without choosing a place |
| `Settings` | Ayarlar | Settings |
| `BackInbox` | Gelen Kutusu’na dön | Back to Inbox |
| `SecLook` | Görünüm ve dil | Appearance and language |
| `SecMotion` | Hareket | Motion |
| `SecFolders` | İzlenen klasörler | Watched folders |
| `SecExclusions` | Hariç tutulanlar | Exclusions |
| `SecProjects` | Projeler ve ipuçları | Projects and clues |
| `SecVersions` | Dosya güncellenince | When a file changes |
| `SecPrivacy` | Gizlilik ve indeks | Privacy and index |
| `SecKeys` | Kısayollar | Shortcuts |
| `SecAbout` | Hakkında | About |
| `Now` | Şu an: {0} | Now: {0} |

Ayar satırlarının açıklama metinleri taslaktaki `S` nesnesinden birebir alınır.

### Taslakta görünmeyen durumlar
| Anahtar | TR | EN |
|---|---|---|
| `EmptyTitle` | Kutuda karar bekleyen dosya yok. | No file is awaiting a decision. |
| `EmptyBody` | İzlenen konuma yeni dosya gelince burada görünür. | New files in the watched location appear here. |
| `NotFound` | Bulunamadı | Not found |
| `NotIndexed` | İndekslenemedi | Could not be indexed |
| `NoPreview` | Bu dosya için önizleme yok. | No preview for this file. |

### Gerekçe kalıpları
Core `kod + parametre` döndürür. Örnekler (yeni kod eklenince metni UX yazar):

| Kod | Etiket TR / EN | TR | EN |
|---|---|---|---|
| `NameHasProject` | Dosya adı / File name | Proje adı “{0}” geçiyor. | The project name “{0}” appears. |
| `ToolNameOnly` | Dosya adı / File name | Yalnız araç adı “{0}” var. | Only the tool name “{0}” is present. |
| `TextHasTool` | Metin / Text | Araç adı “{0}” geçiyor. | The tool name “{0}” appears. |
| `ProjectLabel` | Proje etiketi / Project label | “{0}” etiketi yalnız {1} projesinde kullanılıyor. | The label “{0}” is only used in project {1}. |
| `AliasShared` | Proje takma adları / Project aliases | Ortak ad “{0}”; projeler: {1}. | Shared name “{0}”; projects: {1}. |
| `ApprovedTarget` | Onaylanmış hedef / Approved target | Onayladığınız hedef: {0}. | Your approved target: {0}. |
| `InsideGitRepo` | Git deposu / Git repository | Dosya bir Git deposunun içinde; taşımak depoyu bozabilir. | The file is inside a Git repository; moving it may break the repo. |
| `ExtensionOnly` | Kural / Rule | Uzantı tek başına proje seçmez. | A file extension alone never picks a project. |
| `SamePathSaved` | Konum ve ad / Location and name | Aynı klasörde, aynı adla kaydedildi. | Saved in the same folder under the same name. |

Dosya ve klasör adları çevrilmez. Tarih, saat ve sayı seçili kültüre göre biçimlenir.

# Gelen Kutusu: üç görsel yön

Başlangıç: `index.html`. Her yön tek dosyadır, dış bağlantı kullanmaz. Tüm veriler kurgusaldır.

**Deneme:** satıra tıklayın veya ok tuşlarıyla gezin. Karar tuşları TR: T (Taşı), B (Bağla), K (Beklet), Y (Yok say); EN: M, L, H, I. Onayda varsayılan Vazgeç'tir, Esc kapatır.
Örnekler: ekran görüntüsü (güçlü), `Kalibre_hata.png` (belirsiz), kurulum kılavuzu (iki koleksiyona bağlanır), `Atlas toplantı notları.docx` (aynı ad çakışması, Taşı kapalı).

Üç yönde ortak davranış: hedefi olmayan dosyada Taşı kapalıdır; çakışmada Taşı kapalıdır ve yeniden adlandırma sunulmaz; "Taşındı" yalnız taslaktaki bir etikettir.

Açık sorular (ürün kararı): düzeltme akışı ("yalnız bu dosya" / "kuralı kaydet"), belirsiz dosyada elle hedef seçme ve "Kopya oluştur" bu taslaklarda yoktur.

## A · Manşet (`a-manset.html`)
**Fikir:** Baskı sayfası düzeni. Öneri büyük serif bir cümle olarak okunur; gerekçeler numaralı dipnottur, üzerine gelince önizlemede ilgili yer işaretlenir. Kalın çizgiler, köşesiz yüzeyler, tek mürekkep mavisi. Onay bir "sevk fişi": eski yol üstte, yeni yol altta. Yazı: Sitka, Segoe UI, Cascadia Mono. Yoğunluk düşük.

**Güçlü:** En kolay anlaşılan yön; öneri ve gerekçe güven verir. Karakteri belirgin. WPF'te en az riskli olanlardan.
**Zayıf:** Aynı anda az dosya görünür; çok dosyalı günde yavaş kalır. Büyük cümleler her dil ve durum için ayrı yazılmalıdır. Küçük pencerede alt kısım kaydırılır.

**WPF'te zorlanılacaklar:**
- Cümle içinde vurgulu klasör adı: `TextBlock` + `Inline`. Core cümle döndürmediği için kaynak metinde yer tutuculu kalıp ve Inline üreten bir yardımcı gerekir. Türkçe ekler için kalıp, klasör adından sonra "klasörü" gibi bir sözcükle kurulmalı.
- Büyük harfli, harf aralıklı etiketler: WPF'te `letter-spacing` yoktur; aralıktan vazgeçmek veya özel denetim gerekir. Büyük harfe çevirme dile duyarlı yapılmalı (İ/ı).
- Sitka'nın optik boyutları (Display/Banner) Windows sürümüne göre farklı adla gelebilir; yedek yazı tipi Cambria.

## B · Pano (`b-pano.html`)
**Fikir:** Ölçü aleti gibi yoğun çalışma yüzeyi. Güce göre gruplu tablo, üç çubuklu güç göstergesi (yüzde yok), sağda denetçi (yol klasör basamaklarıyla), altta tuşlu komut çubuğu. Onay alttan açılan çekmece; yollar basamak basamak karşılaştırılır. Grafit ve kehribar. Yazı: Bahnschrift, Segoe UI, Cascadia Mono.

**Güçlü:** Bir bakışta en çok dosya; klavyeyle çok hızlı. Yol farkı en net burada. Büyüyen listeye dayanır.
**Zayıf:** İlk kullanımda teknik ve soğuk gelebilir. Önizleme küçük. Uzun adlar tabloda kesilir (tam ad denetçide). "wow" etkisi en sakin olan.

**WPF'te zorlanılacaklar:**
- `DataGrid`/`ListView` gruplama ve yapışkan başlık şablonu; sanallaştırma gruplamayla birlikte açıkça etkinleştirilmeli.
- Bahnschrift'in dar (condensed) kesimi `FontStretch` ile her makinede aynı sonuç vermeyebilir.
- Uzun yolların `\` noktalarından kırılması için sıfır genişlikli boşluk eklemek gerekir; bu karakter kopyalanan metne girmemelidir.

## C · Rota (`c-rota.html`)
**Fikir:** Karar mekânsaldır. Solda dosya kartları, ortada dosyanın kendisi, sağda hedefler. Düz hat taşıma önerisi, kesik turkuaz hat bağlantı, noktalı gri hat belirsizlik. Düğmenin üzerine gelince sonuç önceden canlanır. Onay iki istasyonlu bir hattır; çakışmada hat kesilir. Yazı: Segoe UI Variable. Sağ panel yerine tüm sahne önizleme panelidir (plandan bilinçli sapma).

**Güçlü:** En akılda kalıcı yön. "Bir dosya, iki koleksiyon, yerinde kalır" fikri anlatmadan anlaşılır.
**Zayıf:** Geniş pencere ister. Aynı anda tek dosyaya odaklanır. İkiden çok hedefte hatlar kalabalıklaşır; üst sınır veya liste görünümü gerekir. Mevcut yol ile hedef yol ekranın iki ucundadır.

**WPF'te zorlanılacaklar:**
- Hatlar: `Path` + `BezierSegment`; pencere boyutu ve dile göre kart konumundan yeniden hesaplanmalı (özel `Panel` veya davranış).
- Çizilme animasyonu `StrokeDashOffset` ile yapılır; dash birimi çizgi kalınlığına bağlıdır.
- Büyük `DropShadowEffect` yüzeyleri yazıyı bulanıklaştırabilir ve yavaşlatır; gölge ayrı bir arka `Border`'a verilmeli.
- Üzerine gelince önizleme: `Storyboard` ve görsel durumlar; Windows "animasyonlar kapalı" ayarında devre dışı kalmalı (üç yön için de geçerli).

## Ortak WPF notları
- Tema renkleri `DynamicResource` anahtarlarına birebir taşınabilir.
- Onay penceresinde Vazgeç hem `IsDefault` hem `IsCancel` olmalı; Taşı varsayılan olmamalı.
- Önizlemeler taslakta çizimdir; gerçek PDF/Office önizlemesi ayrı bir teknik iştir.

## D · Manşet + Rota (`d-karisim.html`): ilk karışım (karşılaştırma için)
A’nın tipografisi, ferahlığı ve cümle biçimindeki önerisi; C’nin rota çizimi ve onay ekranı. Ayrıca Dilim 2 için "yeni hali mi?" sorusu ve sormadan aktarma taslağı (listede 5 ve 6). Uygulama ayrıntıları: `../system.md`.

## E · Hat (`e-karisim-2.html`): önceki öneri
Aynı A+C kimliği. Tek kalın hat: kutudaki satır → dosya → istasyon. Dosyanın üzerinde fosforlu gerekçe işaretleri, art arda karar ve geri al, koleksiyona sürükle-bırak, ilk açılış ve boş kutu ekranları. Ayrıntı: `../system.md`.

**WPF riskleri:** hat konumlarının yerleşimden ölçülmesi; akış animasyonu; gerçek dosya önizlemesi ve gerekçe metninin konumu (OCR/PDF koordinatı gerekir); Mica; cümle içinde `Inline` vurgu; `text-wrap: balance` karşılığı yok.

## I · Tezgâh ve Ayarlar (`i-ayarlar.html`): onaylandı
H’yi denedikten sonraki geri bildirim için. Alttaki taralı şerit taslak aracıdır. Derin bağlantı: `#page=settings&sec=priv&lang=en&theme=dark&nolab=1`.

- **Ayarlar:** raydan veya `Ctrl+,`; tam sayfa, `Esc` döner. Dil ve tema yalnız burada. Henüz çalışmayanlar dilim etiketiyle ve kapalı denetimle durur.
- **Pencere tuşları:** 44×44 tıklama alanı, içinde 34×28 yuvarlatılmış kare. Küçült çizgisi iner, büyüt karesi genişler, kapat kızarır ve çarpı döner. WPF: `WindowChrome`; yaslama menüsü için büyüt tuşu `WM_NCHITTEST`’te `HTMAXBUTTON` döndürmeli, o tuşun üzerinde/basılı durumu `WM_NCMOUSEMOVE`, `WM_NCLBUTTONDOWN/UP`, `WM_NCMOUSELEAVE` ile elle yönetilir.
- **Ana ekran:** iç içe kutular kalktı (kabuk, kuyruk paneli, sahne kartı). Başlık solda, önizleme zeminde duran tek nesne; üç sütun aynı üst ve alt çizgide.
- **Fiiller:** “Buraya bağla” yerine “Projeye ekle” (dosya yerinde kalır); taşıma “Buraya taşı · onay ister”. Tuş TR `E`, EN `A` (önceden `B`/`L`). Sürüklerken bırakma alanı bu iki satırdır.
- **WPF notu:** önizleme gölgesi ayrı `Border`; arkasındaki ışık `RadialGradientBrush`; başlık altındaki renkli çizgi `TextDecoration` (kalın, saydam); `text-wrap: balance` karşılığı yok.
- **Taslakta yok:** ilk açılış, boş kutu ayrıntısı ve sürüm sorusu ekranı (H ve `system.md` geçerli). Hedef seçici sadeleştirilmiştir; uygulamadaki arama ve çoklu seçim korunur.

## H · Düzeltmeler (`h-duzeltmeler.html`): seçildi (2 · C · kısa yol)
G seçildikten sonraki kullanıcı geri bildirimi için. Üstteki taralı şerit taslak aracıdır, uygulamaya girmez.

- **Şekil:** hap ve daire düğme yok. Denetim 6, etiket ve tuş 4, kart 12, pencere 14. Yalnız rayın düğüm noktaları yuvarlaktır.
- **Karar alanı:** 1 tek ana eylem (kartın içinde, hedefi düğmede yazar) · 2 hedefte karar (koleksiyon kartlarında) · 3 seç, gör, uygula (Enter).
- **Dil ve tema:** A raydan "Görünüm" menüsü · B "Ayarlar" paneli · C başlık çubuğunda iki açılır liste. Üçünde de "Windows’u izle" vardır.
- **Kendi hedefiniz:** `S` (EN `C`) veya "Başka hedef…". Aranabilir liste; Boşluk ile birden çok koleksiyon, Enter; klasöre taşıma her zaman onay ekranı açar; `Ctrl+O` Windows klasör penceresi (taslakta benzetim; WPF `Microsoft.Win32.OpenFolderDialog`).
- **Kullanım düzeltmeleri:** kuyrukta uzun ad ortadan kısalır, seçilide `_` ve `-` yerinden kırılır; yollar basamak basamak, "Tam yol" ile eksiksiz; onayda klasör ve ad ayrı satır; ana düğme hedefi söyler; sayılar düğmeye benzemez.
- **Açık kararlar:** onay ekranı dışında kısa yol gösterimi (`system.md` "yol kısaltılmaz" diyor); Git deposundaki dosya elle de taşınamaz; Core, elle seçilen klasör için de çakışmayı denetlemeli (taslak yalnız önerilen hedefte gösterir).

## G · Cam Tezgâhı (`g-karisim-4.html`): seçilen yön
F’nin davranışı aynen; görünüm yeniden kuruldu. Yumuşak cam pencere ve dar ray, büyük durum başlığı ve sayı hapları, zaman çizgili kuyruk, ortada dosya kartı, altında koyu karar çubuğu, sağda üst üste dosya katmanlı koleksiyon kartları ve saatli geçmiş. Kalın hat yerine ince, ışıklı ve akan noktalı ray. Serif yerine Segoe UI Variable. Referanslar: `../references.md` (altıdan ikisi görülebildi). Ayrıntı: `../system.md`.

**F’den yeni:** koleksiyon kartında o koleksiyondaki son dosyalar; başlıkta güç ve çakışma sayıları; kuyrukta "aynı ad" işareti; hedef kartında onaydan önce çakışma uyarısı.

**Ek WPF riskleri:** pencere içi 28 yarıçaplı yarı saydam kabuk (bulanıklık yok, Mica yeter); seçili satırın panel dışına taşması (`ListView` kırpması); geniş gölgeler; boncuk için `MatrixAnimationUsingPath`.

## F · Hat 2 (`f-karisim-3.html`): önceki öneri
E’nin aynısı, artı: sürüklerken hat karta bağlanır ve hedefe kenetlenir; bırakmadan önce sonuç cümle olarak yazılır; vazgeçince kart geri yaylanır; kuyrukta küçük resimler; istasyonlarda bu oturumda eklenenlerin rafı. İlham referansları görülemediği için onlara dayanmaz (`../references.md`).

**Ek WPF riskleri:** küçük resim üretimi ve önbelleği (dosya içeriği diske veya günlüğe yazılmamalı); sürüklerken her fare hareketinde hat hesabı.

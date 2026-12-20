# Ürün planı (özet)

## Ürün
Dosyalar her zamanki gibi bırakılır; uygulama neyin nereye ait olabileceğini gösterir ve seçilen dosyayla işi bitirmeye yardım eder. Explorer'ın yerini almaz. İlk kullanıcı: aynı gün birkaç proje arasında gidip gelen biri.

## Gelen Kutusu
- Kullanıcı izlenecek konumları seçer (ilk öneri Masaüstü; yol Windows'tan okunur). Tüm disk taranmaz. Mevcut dosyaları içe alma ayrı seçimdir.
- Aktif proje yok, kayıt başına bildirim yok.
- Sağ panel: önizleme, mevcut yol, önerilen hedef, gerekçe.
- Kararlar: **Taşı** (eski/yeni yol gösterilir, onay istenir), **Bağla** (dosya yerinde kalır, bir veya birkaç koleksiyonda görünür), **Kopya oluştur** (yalnız istenirse), **Beklet / Yok say**.
- Koleksiyon klasör değildir. Git reposundaki script taşınmaz, önce bağlantı düşünülür.

## Öneri
- Önce kurallar ve doğrulanabilir ipuçları: dosya adı, metin/OCR, proje takma adları, onaylanmış hedefler. Uzantı tek başına proje seçmez.
- Seviyeler: Güçlü / Belirsiz / Eşleşme yok. Yüzde gösterilmez.
- Düzeltmede "yalnız bu dosya" ve "kuralı kaydet" ayrıdır. Gözetimsiz taşıma yok.
- Örnekler: (1) ekran görüntüsünde araç adı + projeye özgü etiket → güçlü öneri; (2) yalnız araç adı → beklet; (3) iki projeye yarayan kılavuz → yerinde tut, ikisine bağla.

## Hızlı İşlem (sonraki dilim)
Seçili dosya: solda önizleme, sağda 3–4 eylem, altta çıktı konumu. Global kısayol ve tekerlek tıklaması v1'de yok; panoya yapay Ctrl+C gönderilmez.

## Arama ve bağlam (kademeli)
Ad, etiket, proje, not → düz metin → PDF metni → OCR. İndekslenemeyen dosya "İndekslenemedi" görünür. Dışarıda taşınan dosya "bulunamadı" işaretlenir.

## Veri modeli
Dosya kaydı, koleksiyon, dosya-koleksiyon bağı, kaynak ipucu/OCR/indeks, kural, öneri ve gerekçesi, işlem grubu ve satır sonucu.

## İzleme hattı
Windows olayı → kuyruk ve birleştirme → kopyalamanın bitmesini bekle → izin/filtre → metin/özellik → öneri → kutu. FileSystemWatcher tek kaynak değil; yeniden tarama ve uzlaştırma yapılır. Uygulamanın kendi taşıdığı dosya yeni sayılmaz.

## Veri güvenliği sözleşmesi
1. Planla: kaynak, hedef, işlem türü, çakışma. v1'de üzerine yazma yok.
2. Yürütmeden hemen önce yeniden doğrula.
3. Satır satır sonuç: tamamlandı / atlandı / başarısız. v1 yalnız yerel klasörler, aynı disk.
4. Günlük yeniden başlatmada kalır; yol dolmuş veya dosya değişmişse otomatik geri alma yok. Belirsiz satır tekrar yürütülmez.
5. Geçici dosyalar, Git iç dizinleri ve bağlantı döngüleri hariç. İçerik günlüğe yazılmaz.

## Dilimler
1. **Hafta 1:** iki kurgusal proje, tek izlenen test klasörü, üç örnek dosya. Yeni dosya bir kez listelenir; biri gerekçeli öneri alır, biri bekletilir, biri iki koleksiyona bağlanır. Gerçek taşıma yok; tek dosyanın taşıma planı önizlenir, aynı ad varsa durduğu test edilir. İlk öneri test kuralıyla; OCR yok.
2. **Hafta 2–3:** SQLite, onay, çakışma, kısmi sonuç, güvenli geri alma, ad/not araması.
3. **Hafta 4–5:** PDF metni, script indeksi, OCR, proje ipuçları.
4. **Hafta 6–7:** Hızlı İşlem, görsel dönüştürme, Explorer girişi denemesi, Excel→PDF teknik kapısı.
5. **Hafta 8–10:** günlük kullanım betası.

## Sonrası
Excel→PDF (Excel'in kendi çıktısı referans; gizli sayfa çıkmaz; bir sayfa genişliğine sığdır; önizlenen PDF kaydedilir; makro çalışmaz), toplu adlandırma, karartma, tarifler, diğer Office, video, VELA bağlantısı.

## Kapsam dışı
Çoklu kullanıcı, sunucu, eşitleme, otomatik silme, bulut özellikleri.

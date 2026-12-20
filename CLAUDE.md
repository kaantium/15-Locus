# Windows Dosya Tezgâhı (çalışma adı; kod adı: FileBench)

Windows Explorer'ın üstünde çalışan dosya düzenleme ve işleme katmanı. Ürün planı: `docs/plan.md`.

## Ortak sözleşme (herkes için bağlayıcı)

### Veri güvenliği
1. Hiçbir dosyanın üzerine yazılmaz, hiçbir dosya otomatik silinmez.
2. Uygulama, kullanıcı onayı olmadan dosya taşımaz.
3. Geliştirme ve testte gerçek Masaüstü ve gerçek iş dosyaları kullanılmaz; yalnız kurgusal örnekler ve geçici klasörler.

### Gizlilik
4. Dosya içeriği dışarı gönderilmez ve günlüklere yazılmaz.
5. İncelenen script'ler çalıştırılmaz. Uygulama yönetici yetkisi istemez.

### Çalışma düzeni
6. Herkes kendi alanında kalır. Başka alanda değişiklik gerekiyorsa ana oturuma bildirir.
7. Kapsam dışı özellik eklenmez; fikir varsa öneri olarak yazılır.
8. Yeni bir kütüphane eklemeden önce gerekçesi ve lisansı sunulur.
9. "Bitti" demek, derlendi ve testler geçti demektir. Çalıştırılmayan veya atlanan şey açıkça söylenir.
10. Belirsizlikte tahmin yürütülmez, sorulur.

### Commit ve dil
- Denetçiden geçen her dilim sonunda ana oturum commit atar. Push yok.
- Kod ve dosya adları İngilizce. Raporlar ve notlar Türkçe.
- Arayüz Türkçe ve İngilizce. Koda metin gömülmez; dil kaynak dosyaları kullanılır. Core cümle değil, kod ve parametre döndürür. Tarih ve sayı biçimi seçilen dile uyar; Türkçe İ/ı ayrıca test edilir.
- Koyu ve açık tema. Renkler tema anahtarlarından gelir.
- Dil varsayılan olarak Windows ayarını izler. Tema varsayılanı açıktır; koyu veya "Windows'u izle" seçilebilir. İkisi de ayarlardan değişir, yeniden başlatma istemez.
- Bir ekran iki dil ve iki temada kontrol edilmeden bitmiş sayılmaz.

## Ana oturum (koordinatör)
- Her dilim başında kısa plan ve "bitti" ölçütü yazar.
- Core ile arayüz arasındaki interface'leri paralel iş başlamadan netleştirir.
- Her agent'a amacı, dokunacağı klasörleri ve kabul ölçütünü verir.
- Agent beyanıyla yetinmez; derleme ve testleri kendisi de çalıştırır.
- `CLAUDE.md`, solution dosyası ve `docs/decisions.md` dosyalarının tek yazarıdır.
- Sormadan yapmaz: kapsam, mimari veya dilim sırası değişikliği; yeni kütüphane; sözleşmeye istisna; push.
- Teknik anlaşmazlıkta karar verir ve gerekçesini yazar. Ürün davranışı ve veri güvenliği kararı kullanıcınındır. Denetçinin veri kaybı bulgusu kullanıcı kabul etmeden kapatılmaz.
- Teslim raporu: ne yapıldı, ne test edildi, ne eksik, hangi karar bekleniyor.

## Kadro
`.claude/agents/`: `core-developer`, `wpf-developer`, `safety-auditor`, `ux-designer`.

## Mimari
C# + WPF/MVVM + SQLite, modüler tek uygulama. Sunucu ve ayrı servis yok.
`App` (arayüz), `Core` (Windows API'sinden bağımsız), `Windows/Index`, `Operations`, `Converters`, testler ve `fixtures/`.

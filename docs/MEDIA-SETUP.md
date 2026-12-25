# Geliştirme ortamı medya dosyaları

Yemek ve üretici görsellerinin veritabanındaki adresleri `/uploads/foods/...` ve
`/uploads/producers/...` biçimindedir. Dosyalar Git deposuna eklenmez. SQL yedeği
tek başına bu dosyaları içermez; medya dizini ayrıca yedeklenip yeni bilgisayara
taşınmalıdır.

Varsayılan geliştirme medya kökü `%LOCALAPPDATA%\HomemadeFood\media\wwwroot`
dizinidir. `HOMEMADEFOOD_MEDIA_WEBROOT` ortam değişkeni veya aşağıdaki
`-MediaRoot` parametresiyle başka bir mutlak dizin seçilebilir. Bu dizin Git
depolarının dışında tutulmalıdır.

Backend deposunun kökünden, mevcut medya yedeğini bir kez içe aktarın:

```powershell
.\scripts\Import-DevelopmentMedia.ps1 -SourceWebRoot '<MEVCUT_VEYA_YEDEKTEN_GERI_YUKLENMIS_WWWROOT>'
```

İçe aktarma yalnızca `uploads/foods` ve `uploads/producers` dosyalarını kopyalar;
kaynak dosyaları silmez. Aynı dosya zaten varsa SHA-256 değerini karşılaştırır,
farklı içeriğin üzerine yazmadan durur. Yeni bir clone üzerinde medya yedeği
bulunmuyorsa eski yemek görselleri yüklenemez; dosyaları API veya SQL yedeğinden
yeniden üretmeye çalışmayın.

Backend'i derleyip aynı medya köküyle başlatın:

```powershell
dotnet build .\HomemadeFood.Api\HomemadeFood.Api.csproj
.\scripts\Start-Development.ps1 -Port 5062
```

Port doluysa `-Port` ile değiştirin. Başka bir medya kökü kullanılıyorsa hem
içe aktarma hem başlatma komutuna `-MediaRoot '<DIZIN>'` ekleyin. Başlatma
betiği backend'e `--webroot` geçirir; böylece görseller aynı kökten sunulur ve
yeni yüklemeler de oraya kaydedilir. `wwwroot/.gitkeep`, özel medya kökü
seçilmediğinde boş varsayılan web kökünün clone sonrasında mevcut olmasını
sağlar. `wwwroot/uploads/` Git tarafından yok sayılır.

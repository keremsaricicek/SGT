# Spec 045: Kasa, oyuncu, masa/slot, host raporları ve sabah mutabakatı (R2)

Modül: Reporting (+ Finance, GamingFloor, Loyalty sözleşmeleri) · Ürün: S Plus · Durum: Taslak (04.12.2026)
Ekranlar: report.cage, report.live, report.slot, report.player, report.host, report.reconciliation

## Amaç
Yönetici ve müdür, tarih aralığı verip kasa/drop/hold, oyuncu değeri, masa/slot performansı ve host raporlarını görür;
sabah kasa ↔ drop ↔ muhasebe ↔ F&B ↔ folio fark listesine bakar. Rapor modülü başka modülün tablosuna erişmez (K2):
yalnız Contracts sorguları kullanılır; kaynağı olmayan bölüm "veri yok" döner (lisanssız/henüz bağlanmamış ürün).

## Kabul kriterleri
- KK1: Her rapor bir strateji sınıfıdır (`IReportDefinition`: kod, yetki, başlık, sütunlar); yeni rapor yeni sınıf demektir.
  Çıktı ortak tablodur (sütunlar + satırlar); aynı çıktı dışa aktarımda (Spec 047) kullanılır.
- KK2: Tarih aralığı zorunludur (başlangıç ve bitiş); bitiş bugünden ileri olamaz, aralık en çok 93 gündür; aksi 400.
- KK3: Satırlar sayfalanır (sayfa ≥ 1, boyut 1–500); yanıt toplam satır sayısını verir. Okuma önceden hesaplanmış günlük özetlerden yapılır
  (gün başına bir sözleşme sorgusu; satır başına sorgu yok); işlem kilidi/RepeatableRead yoktur.
- KK4: Kasa raporu (`report.cage:view`): gün ve para birimi bazında çip satışı, çip bozdurma, net, döviz alım/satım, kapanış farkı;
  Drop/Hold raporu (aynı yetki): **drop = oyuncu hesabı buy-in toplamı (nakit buy-in + marker verilen)**; çip satışı drop sayılmaz (Contracts'ta ayrı drop sayımı yok; tanım sahip onayı bekliyor, bkz. docs/denetim/2026-12-04-rapor-kaynaklari.md), casino sonucu (canlı oyun), hold % = sonuç / drop (drop 0 ise boş).
- KK5: Masa performansı (`report.live:view`): saat bazında (rating bitiş saati, iş günü saat dilimi) masa ve para birimi kırılımıyla biten rating, teorik kazanç, casino sonucu, sapma (sonuç − teorik).
  Slot performansı (`report.slot:view`): gün/para birimi bazında giren, makine kazancı, hold %.
- KK6: Oyuncu değeri (`report.player:view`; ADT, toplam bahis, kayıp/kazanç, comp, loyalty) ve host/PR raporu (`report.host:view`)
  salt-okuma Contracts sorgularından (GamingFloor `IPlayerPlayQuery`, Loyalty `IPlayerLoyaltyReportQuery`, Finance `IPlayerAccountReportQuery`,
  CasinoPlayer `IPlayerReportQuery`) alınır. Raporda yalnız oyuncu numarası bulunur (ad yok). Host satırı: atanan oyuncu, ziyaret (oynanan gün), teorik kazanç, comp, tahsilat (marker geri ödeme).
- KK7: Sabah mutabakatı (`report.reconciliation:view`): çiftler kasa↔drop, kasa↔muhasebe, F&B↔muhasebe, F&B↔folio; para birimi bazında
  fark = sol − sağ. İki taraf da varsa Fark/Eşleşti, biri yoksa "veri yok" satırı döner (kasa tarafı Finance sözleşmesinden net çip akışı; drop tarafı oyuncu hesabı buy-in + marker).
- KK8: Rapor yetkisi rapor koduna bağlıdır; tüm sorgular tenant kapsamlıdır; yetkisiz 403.
- KK9: Para tutarları decimal'dir; sayılar biçimlendirilmeden değişmez kültürle (nokta ondalık) taşınır.

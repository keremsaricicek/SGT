# Spec 074: Kat hizmetleri görev atama, oda durum raporu

Modül: Hotel (#38)

## Kabul kriterleri
- KK1: Görev: odaya, bir kullanıcıya; tür Cleaning/Inspection/Turndown/DeepClean; not ≤ 200 (kişisel veri yok). TaskId idempotency anahtarı.
- KK2: Durum yalnız ileri: Atandı → Sürüyor → Bitti; Atandı/Sürüyor → İptal. Aynı duruma tekrar istek etkisiz. Görev oda temizlik durumunu değiştirmez (o, Spec 043 adımlarıyla).
- KK3: Görev listesi (durum/atanan/oda süzgeci, imleçli).
- KK4: Oda durum raporu: oda başına temizlik durumu, doluluk (girişli konaklama), bugün çıkış, açık görev sayısı; özet sayılar; üç sorgu, satır başına sorgu yok.
- İzinler: `hotel.housekeeping:assign` (atama, iptal), `update` (başlat/bitir).

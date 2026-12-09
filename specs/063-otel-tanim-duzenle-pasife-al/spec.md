# Spec 063: Oda tipi ve oda düzenleme, pasife alma

Modül: Hotel

## Kabul kriterleri
- KK1: Oda tipi düzenleme yalnız ad ve azami kişi; kod/para birimi/fiyat/KDV değişmez (fiyat değişimi fiyat planıyla).
- KK2: Oda düzenleme numara (tekil) ve kat.
- KK3: Oda tipi pasife alma: aktif oda veya açık rezervasyon/konaklama varsa reddedilir; pasif tip yeni rezervasyon almaz. Oda pasife alma: dolu oda reddedilir; pasif oda satılamaz.
- KK4: Aktifleştirme geri alır; aynı durumda tekrar etkisiz. İzinler `edit`, `deactivate` ayrı.

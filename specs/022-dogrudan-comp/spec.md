# Spec 022: Doğrudan comp — host/yetkili oyuncuya doğrudan comp verir

Modül: Loyalty · Ürün: S Plus · Durum: Kod tamam · Değer hareketi: **insan uzman finans onayı bekliyor**
Ekranlar: loyalty.comp (yeni işlemler: give, policy_propose, policy_approve)
Kaynak: `docs/kararlar.md` "Comp ve mobil (23.11.2026)": comp talep edilmez; yetkili personel açıklama yazarak doğrudan verir.

## Amaç
Host veya yetkili personel, oyuncuya yemek/içecek, oda, ulaşım, cashback veya nakit comp'u açıklama yazarak
doğrudan verir. Tek işlem tavanı, kullanıcı başına günlük toplam ve eşik üstü ikinci onay tesis ayarıdır.
(Eski puanla comp isteği — Spec 008 KK6 — bu spec'te dokunulmadan kalır; puan harcama farklı bir yoldur.)

## Kararlar
- Host comp verebilir: evet. Yetki `loyalty.comp:give`; hosta rol ile verilir (demo host rolü dahil).
- Tutar para birimiyle girilir (TRY/EUR/GBP/USD, en çok 2 ondalık, > 0). Limit karşılaştırması TRY karşılığıyladır:
  TRY dışı için verme anındaki **satış kuru** kullanılır (casinonun maliyeti; temkinli). Kur yoksa işlem reddedilir.
- Tesis ayarının **güvenli varsayılanı**: tek işlem tavanı 5.000 TRY, onay eşiği 1.000 TRY, kullanıcı başı günlük toplam 10.000 TRY.
  Ayar tanımlanmamış tesiste bunlar geçerlidir.

## Kabul kriterleri
- KK1: `loyalty.comp:give` yetkilisi comp verir (tür, para birimi, tutar, açıklama zorunlu). TRY karşılığı ≤ eşik ise comp hemen
  **Granted** olur; eşik üstü ise **Pending** olur ve dördüncü göz bekler.
- KK2: TRY karşılığı tek işlem tavanını aşan comp verilemez. Veren kullanıcının o iş günkü (Asia/Famagusta) etkin comp toplamı
  ile bu comp günlük toplamı aşarsa verilemez. Günlük toplam **Pending + etkin** comp'ları sayar (Rejected hariç); onayda
  comp'un kendi (talep) iş günü esas alınır ve comp kendini iki kez saymaz.
  Aynı (tenant, veren, gün) için okuma+yazma `pg_advisory_xact_lock` ile serileştirilir; paralel istekler limiti aşamaz.
- KK3: Pending comp'u, **başka** bir `loyalty.comp:approve` yetkilisi onaylar veya reddeder. Onayda kısıt, tavan, günlük toplam ve kur
  yeniden okunur; onay anındaki TRY karşılığı saklanır. Karar bir kez verilir.
- KK4: Kısıtlı oyuncuya comp verilemez (`IPlayerStatusQuery`): hem vermede hem onayda. Oyuncu yoksa hata.
- KK5: Cashback ve Nakit türleri etkin olduğunda (Granted veya Approved) Finance'e `CashCompGrantedV1` olayı üretilir
  (oyuncu, para birimi, tutar, kur, denetim bilgisi). Reddedilen comp olay üretmez. Finance tüketimi ayrı iştir.
- KK6: `CompId` istemci idempotency anahtarıdır; aynı anahtar aynı içerikle saklanan sonucu döner, farklı içerikle
  `Loyalty.DuplicateRequestMismatch`. Kayıt (tenant, id) birincil anahtarlıdır.
- KK7: Her adım (verme, onay bekliyor, onay, red) `DirectCompChangedV1` ile denetime düşer; olay `AuditContext`, kullanılan kur ve
  TRY karşılığını taşır. Olay kayıttan kurulur.
- KK8: Doğrudan comp kayıtları silinemez; Pending dışında hiç değişmez; Pending'den yalnızca karar alanları (durum, karar veren/zamanı,
  onay anı kuru/TRY karşılığı) yazılabilir. Tutar, tür, oyuncu, açıklama değişmez (DB tetikleyicisi).
- KK9: Ayarlar (tavan, eşik, günlük toplam) dört gözlüdür: `loyalty.comp:policy_propose` önerir, **başka** biri
  `loyalty.comp:policy_approve` ile onaylar/reddeder; onaylanınca yeni ayar geçerli olur, önce/sonra değerleri denetime düşer.
  Ayar tutarlılığı: 0 < eşik ≤ tavan ≤ günlük toplam, en çok 2 ondalık.
- KK10: `loyalty.comp:view` yetkilisi comp'ları (oyuncu/durum süzmeli, imleçli sayfalı) ve geçerli ayarı görür.
- KK11: Açıklama alanına kişisel/sağlık verisi yazılmaz (arayüz uyarısı); silme/anonimleştirme listesindedir.

## Dışı
Finance'in cashback olayını tüketmesi (kasa çıkışı); mobil (yalnız görüntüleme); puan düşümü.

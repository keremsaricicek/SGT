# Spec 038: İK vardiya planlama, kart ile giriş-çıkış, izin/rapor, fazla mesai

Modül: HumanResources · Ürün: S Plus · Durum: Tamamlandı (04.12.2026)
Ekranlar: hr.shifts, hr.attendance, hr.leave, hr.overtime

## Kabul kriterleri
- KK1: `hr.shifts:plan` personele vardiya atar (başlangıç/bitiş UTC, 15 dk–16 saat, alan etiketi); aynı personelde çakışan vardiya reddedilir; iptal edilebilir.
- KK2: Personele personel kartı atanır (`hr.employees:assign_card`); kart numarası şifreli + kör indeks, tenant içinde benzersiz, aktif personelde tek kart.
- KK3: `hr.attendance:clock` kart numarasıyla giriş/çıkış yazar; okuyucu cihaz-bağımsız `IStaffCardReader` portuyla okunur (varsayılan: yapılandırılmamış adaptör,
  testte sahte). Giriş-çıkış sırayla gider (içerideyken tekrar giriş, dışarıdayken çıkış reddedilir). Kayıtlar append-only.
- KK4: `hr.attendance:correct` elle kayıt ekler (gerekçe zorunlu, kaynak Manual); mevcut kayıt silinmez/değişmez.
- KK5: Kart yoksa/iptal/çıkmış personelde giriş reddedilir. Aynı `RequestId` ile tekrar aynı sonucu döner.
- KK6: İzin/rapor (`hr.leave:request|approve`): tür Annual, Sick, Unpaid, Other; tarih aralığı çakışmaz; dört göz: onaylayan talep edenden farklı.
  Onayda çakışma yeniden doğrulanır. Rapor/izin bilgisinde sağlık verisi yazılmaz (serbest metin uyarısı).
- KK7: Fazla mesai (`hr.overtime:request|approve`): gün + dakika (1–720); dört göz; onaylı mesai bordroya girer (Spec 039).
- KK8: Listeler imleçli; her adım denetime düşer (`WorkforceChangedV1`).

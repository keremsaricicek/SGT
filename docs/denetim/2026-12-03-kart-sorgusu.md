# Kart sorgusu ve cihaz kilidi — 2026-12-03

- CasinoPlayer.Contracts: `IPlayerCardQuery.FindByCard(tenant, cardUid)` -> `PlayerCardMatchDto(PlayerId, PlayerNumber, IsRestricted)`; aktif kart yoksa/iptal/biçim geçersizse null. Uygulama: `Application/Cards/PlayerCardQuery` (tenant kapsamlı, kart değeri loglanmaz).
- GamingFloor: `PlayerCardResolver` (Infrastructure) sözleşmeyi bağlar; kısıtlı oyuncunun kartı "tanınmadı". `UnconfiguredPlayerCardResolver` kaldırıldı.
- DeviceGate: `DeviceFailureTracker` + `DeviceLockoutOptions` (vars. 5 hata / 15 dk; ayar `GamingFloor:DeviceLockout:MaxFailures|LockMinutes`). Yalnız kayıtlı terminal izlenir (kayıtsız adlarla bellek şişmez). Kilitliyken doğru sır da reddedilir (`Floor.DeviceLocked`, Forbidden); kilit başlarken tek `DeviceLocked` denetim olayı. Başarıda sayaç sıfırlanır.
- Sınır: sayaç süreç içi (çok örnekte örnek başına).
- Testler: CasinoPlayer 1, GamingFloor 4 yeni; Architecture 8, API 112 yeşil. OpenAPI değişmedi.

# Seçici uçları (2026-12-05, faz0/proje-paketi)

Kaynak: `2026-12-05-web-gecis.md` "Sunucu ucu gerekenler". Hepsi tenant kapsamlı, sayfalı (imleç), `RequirePermission`, yalnız kimlik/ad/kod döner.

## Sunucu
| Uç | Modül | İzin | Not |
|---|---|---|---|
| `GET /hotel/reservations?playerId=` | Hotel | `hotel.reservations:view` | Oyuncu doğrudan ya da bağlı misafir üzerinden; SQL'de süzülür |
| `GET /cage/shifts?status=open|closed|all` | Finance | `cage.shift:view` | Varsayılan açık; imleç (beforeAt, beforeId); geçersiz durum 400 |
| `GET /loyalty/rules/proposals`, `GET /loyalty/comp-policy/proposals` | Loyalty | `loyalty.rules:view`, `loyalty.comp:view` | Varsayılan Pending; Approved/Rejected/All |
| `GET /identity/users/lookup?q=&afterName=&afterId=&activeOnly=` | Identity | `admin.users:view` | Ad/personel kodu öneki; rol/yetki dönmez |
| `GET /identity/me/licenses` | Identity | giriş yeterli | Müşterinin lisanslı ürünleri (Core, SPlus, SSlot, SVista, Assistant) |

Otel vergi önerileri zaten `GET /hotel/settings/tax` (sayfalı) ile geliyor; yeni uç gerekmedi. Puan düzeltme listesi de vardı.
Testler: `tests/Api/.../ChoiceListApiTests.cs` (6), Hotel/Finance/Loyalty işleyici testleri. OpenAPI temiz worktree'de yeniden üretildi.

## Web
- `ShiftSelectField`: açık vardiya listesi (kendi vardiyası başta seçili).
- `ProposalDecisionForm`: öneri kimliği yazmak yerine bekleyen öneri seçilir (kurallar, comp politikası, puan düzeltme).
- `UserLookupField` (yeni): Host sayfasında tüm kullanıcıyı yüklemek yerine sunucuda arama.
- `availableProducts`: menü + lisans kesişimi (S Slot lisansı S Plus'ta sayılır); lisans okunamazsa yalnız menü.
- `LinkedReservations`: `playerId` süzgeci sunucuda.
lint/typecheck/test (175)/build yeşil.

## Kapsam dışı kalan
- İK ekranlarında çalışan kimliği elle (`hr.employee.id`) ve `slice(0, 8)` gösterimleri: İK çalışan arama ucu gerekir.
- Kullanıcı kaydındaki `userId` (Keycloak sub) elle kalır; yeni kullanıcı için doğru davranış.

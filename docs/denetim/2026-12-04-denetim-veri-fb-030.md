# Veri sağlığı denetimi: F&B, Reporting (030), Loyalty IPlayerCompQuery

Karar: Düzeltme gerekli (kritik yok).

1. Yüksek · Reporting/.../Migrations/20261203193559_InitialReporting.cs:~75 (target_proposals): CHECK yok (status listesi, amount>0, currency, decided_by<>requested_by, karar alanı tutarlılığı); karar verilmiş öneriyi koruyan tetikleyici yok. Dört göz kuralı yalnız uygulamada; doğrudan SQL ile onaylanmış hedef değiştirilebilir. Düzelte: yeni migration ile CHECK + guard tetikleyicisi (FB guard_void_requests örneği).
2. Orta · ReportingStore.cs:111: UniqueViolation yakalanıyor ama target_proposals'ta UNIQUE yok (id PK dışında); mükerrer bekleyen öneri engellenmiyor, catch ölü kod. Düzelte: (tenant, period, kind, currency) WHERE status='Pending' kısmi UNIQUE.
3. Orta · ReportingStore.cs:44-52: Active() tüm Approved satırları belleğe çekip gruplar; sınırsız büyür. Düzelte: DISTINCT ON / pencere ile SQL'de.
4. Orta · FbStore.cs:389-391 (SyncRecipe): recipe_lines sil+ekle; DB'de FK yok (menu_item/stock_item), tetikleyici/audit yok. Yetim satır ve geçmiş kaybı. Düzelte: FK + değişiklik audit'i.
5. Düşük · InitialFoodBeverage.cs:~442: tab_payments/tab_lines kapalı adisyona eklenebilir (denge yalnız tabs tetikleyicisinde); denge KDV'siz; ters kalem miktarı orijinali aşabilir; stok bakiyesi >=0 kısıtı yok (bilinçli ise not).
6. Düşük · FbStore.cs:137-143 RedeemedComp: tabs üzerinden SelectMany; tab_payments indeksi mevcut, yeterli. Büyürse doğrudan tab_payments sorgula.
7. Düşük: saklama/arşiv planı (tabs, stock_movements, target_proposals) belgelenmemiş.

Temiz: FB Down tam; tüm sorgular tenant filtreli, ham SQL parametreli (advisory lock). LiveFloorQuery N+1 yok (3 sorgu, sayfalı, kısmi indeksler var); Slots korelasyonlu Any (machine_id, read_at) indeksli. PlayerCompQuery SQL'de toplar, (tenant, player, requested_at) indeksli. ReportCache anahtarı tenant içerir. Testler (PostgreSQL) çalıştırılmadı.

# OpenAPI şema adı çakışması ve demo yenileme (09.12.2026)

## 1. OpenAPI şema kimliği
- Kök neden: ASP.NET Core OpenAPI şema kimliğini yalnız tip adından üretir; iki modülde aynı adlı tip (AdjustmentRequest, SessionView, OpenIncidentRequest...) tek şemada birleşiyordu (ikincisi birincinin şeklini alır, istemci tipi sessizce yanlış).
- Kalıcı çözüm: `src/Bootstrapper/Sgt.Api/OpenApiSchemaIds.cs`, `AddOpenApi("v1", OpenApiSchemaIds.Configure)`. Modül derlemeleri (Infrastructure hariç) taranır; aynı ada sahip tipler **modül önekiyle** yayınlanır (`SlotOpenIncidentRequest`, `AuditOpenIncidentRequest`, `AccountingReasonRequest`, `GamingFloorReadingView`...). Çakışmayan adlar değişmez. Küme derlemeden hesaplanır, sıradan bağımsızdır.
- Test (`OpenApiContractTests`): yayınlanacak adlar benzersiz mi (yeni çakışma doğarsa build sonrası kırmızı, mesaj tipleri listeler); Slot/Audit OpenIncidentRequest ayrı şemalar.
- OpenAPI yeniden üretildi. Web: `SlotReadingView`, `SlotImportReport`, `AuditOpenIncidentRequest` kullanıldı; geçici cast ve elle tip kaldırıldı. Yan bulgu: Slot envanteri okuma satırında `source` değil `method` alanı doğru (eski çakışma yanlış tipi seçtirmişti); düzeltildi.
- Web: lint, typecheck, 259 test, build yeşil. `next.config.ts` `SGT_NEXT_DIST_DIR` ile ayrı derleme klasörü verebilir (paralel derlemeler .next'i ezmesin).

## 2. Demo
- Yeni adımlar (Order 82–87): `TableOpsSeeder`, `SlotShowcaseSeeder`, `PromotionSeeder`, `HotelShowcaseSeeder`, `SurveillanceSeeder`; csproj'a Audit.Application referansı eklendi. Tüm ölçeklerde çalışır (Small dahil), tamamlanma işaretiyle tekrar güvenli. `DemoShowcaseTests` (5) yeni verileri doğrular; Sgt.DemoData.Tests ve DemoSeed testleri yeşil, outbox boş.
- Bildirimler: onay bekleyen comp ve progressive vuruşu olayları müdüre düşer (testle doğrulandı).
- Betik: sekiz yazma adımı (buy-in, comp+onay, folio tahsilatı, fill+onay, el ödemesi+onay, TITO bas+bozdur, kupon, fatura) gerçek formlarla. 8 görüntü: `docs/denetim/2026-12-09-demo/` (masa fill onayı, el ödemesi, promosyon kuponu, otel faturası; koyu/açık). Her görüntüden önce `<html data-theme>` doğrulanır.
- Ortam: sahte OIDC + yerel PostgreSQL (Docker/Keycloak yok). Kasiyer rolüne `cage.tito:view/redeem` eklendi (kasada bilet bozdurma); host Promosyon ekranını görmez, kupon müdürle verilir.

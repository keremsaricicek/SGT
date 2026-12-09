# Spec 084: Gece denetimi zamanlayıcısı

Modül: Hotel · İzin: `hotel.night_audit:configure` (yeni eylem) · Spec 060'ın devamı

## Kabul kriterleri
- KK1 Tenant başına ayar: etkin (varsayılan KAPALI), çalışma saati (yerel, varsayılan 03:00). Değişiklik AuditContext'li ve audit'e yazılır.
- KK2 BackgroundService: etkin tenant için, yerel saat çalışma saatini geçtikten sonra, son kapanan günden sonraki iş günleri (en fazla bugünden önceki gün) sırayla `RunNightAuditCommand` ile kapatılır; Actor sistem kullanıcısı, Reason `AUTO_NIGHT_AUDIT`.
- KK3 Çift çalışma yok: tenant başına kilit + kapalı gün kaydı (mevcut handler); ikinci tetik etkisiz.
- KK4 Kapatılabilir: ayar kapalıyken hiçbir şey çalışmaz; hata servisi düşürmez.
## Uçlar
`GET /api/v1/hotel/night-audit-settings` · `PUT /api/v1/hotel/night-audit-settings`

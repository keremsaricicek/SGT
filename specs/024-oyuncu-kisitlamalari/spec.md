# Spec 024: Oyuncu kısıtlamaları (kendini dışlama, casino yasağı, kara liste)

Modül: CasinoPlayer · Ürün: S Plus · Durum: Taslak (03.12.2026)
Ekran: player.restrictions · Genişletir: Spec 005 KK8–KK10

## Amaç
Üç tür kısıt açıkça ayrılır ve her biri doğru yerde doğru etkiyi yapar: yasaklı veya kendini dışlamış oyuncuya değer
veren hiçbir işlem yapılmaz; kara listedeki oyuncu yalnızca girişte uyarı üretir.

## Kabul kriterleri
- KK1: Kısıt türleri: `SelfExcluded` (oyuncunun kendi talebi), `Banned` (casino yasağı), `Blacklisted` (kara liste).
  `SelfExcluded` ve `Banned` işlemi ENGELLER; `Blacklisted` engellemez, yalnızca UYARI üretir.
- KK2: Aynı türden zaten aktif kısıtı olan oyuncuya aynı tür tekrar eklenemez (409).
- KK3: `IPlayerStatusQuery` sonucu genişler: `IsRestricted` yalnızca engelleyen kısıtları sayar; `HasWarning` kara liste için true;
  `ActiveRestrictions` aktif tür adlarını verir. Eski tüketiciler (Finance, GamingFloor, Loyalty) değişmeden çalışır:
  engelleyen kısıtta değer veren işlem reddedilmeye devam eder.
- KK4: Engelleyen kısıtı olan oyuncuya yeni kart verilemez (kart = puan/comp erişimi).
- KK5: Kısıt kaldırma dört gözlüdür: kaldıran, ekleyen olamaz (Spec 005 KK9); kaldırma kaydı silmez, kaldıranı ve zamanı işaretler.
  Biten (`Until` geçmiş) kısıt otomatik pasif sayılır.
- KK6: Kısıt satırları DB tetikleyicisiyle korunur: silinemez; yalnızca kaldırma alanları bir kez doldurulabilir.
- KK7: `player.restrictions:view` bir oyuncunun tüm kısıt geçmişini (kaldırılanlar dahil) ve tenant'taki aktif kısıtları
  tür süzgeciyle (en çok 200) listeler.
- KK8: Oyuncu arama özeti ve oyuncu kartı `IsRestricted` için yalnızca engelleyen kısıtları sayar; kartta ayrıca `HasWarning` vardır.
- KK9: Her ekleme/kaldırma geçmişe ve denetime düşer (detay: kısıt türü; kişisel veri yok).

## Kapsam dışı
Kısıt bitiş hatırlatması, kara listenin tesisler arası paylaşımı, kendini dışlamada asgari süre kuralı (yasal gereklilik netleşince).

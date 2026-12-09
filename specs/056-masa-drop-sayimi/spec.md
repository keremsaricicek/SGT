# Spec 056: Masa drop sayımı

Modül: Finance · Ürün: S Plus · Ekran: `live.drop` (session, enter, approve, correct) · Yapım listesi #2

## Amaç
Drop kutusu sayım ekibince sayılır; sayılan nakit ana kasaya girer, beklenen ile fark izlenir.

## Kabul kriterleri
- KK1: Sayım oturumu açılır/kapanır (tesis başına tek açık oturum, iş günü Asia/Famagusta); bekleyen giriş varken kapanmaz; kapalı oturuma giriş olmaz.
- KK2: Giriş = masa başına sayılan nakit (para birimi satırları) + pit'in beklenen nakdi; aynı masa oturumda bir kez (düzeltilmiş olsa bile yeni giriş ancak düzeltme onaylanınca).
- KK3: Dört göz; onayda Kasa +, `Drop` hesabı − (dengeli, append-only); sayım sonucu beklenen/sayılan/fark saklanır.
- KK4: Fark ≥ eşik (TRY 1000, diğer 25; mutlak) ise `VarianceFlagged`; olay ve ekran uyarır.
- KK5: Idempotency (RequestId), oturum satırı kilidiyle eşzamanlı girişler sıralanır.
- KK6: Düzeltme yalnız onaylı sayıma, tek seferlik (kısmi tekil indeks), dört gözlü ters kayıt; kasada nakit yetmeli.

#!/bin/bash
# Dikey dilim iskeleti (K2): komut + doğrulayıcı + handler (Application), endpoint (Api), DI kaydı (Infrastructure), test.
# Kullanım: build/new-slice.sh <Modül> <Özellik> <Ad>   (ör. Finance Cage OpenDrawerCount)
#   Modül: src/Modules/<Modül> (önce build/new-module.sh ile oluşturulmuş olmalı)
#   Özellik: Application altındaki klasör (PascalCase, ör. Cage)
#   Ad: komut adı (PascalCase, ör. OpenDrawerCount)
# Üretilen (mevcutsa üzerine yazmaz): Application/<Özellik>/<Ad>{Command,Validator,Handler}.cs, Api/<Ad>Endpoint.cs,
#   tests/Modules/<Modül>/Sgt.Modules.<Modül>.Tests/<Ad>Tests.cs.
# Tek satır enjeksiyon: Api/<Modül>Endpoints.cs (Map<Ad>Endpoint çağrısı) ve Infrastructure/<Modül>InfrastructureModule.cs (DI kaydı).
# Sonra: yetki "<özellik>:<ad>" Identity ekran kataloğuna eklenir; iş kuralı Handler'a yazılır.
# Derleme: dotnet build Sgt.slnx (uyarı = hata). Test: dotnet test tests/Modules/<Modül>/Sgt.Modules.<Modül>.Tests
set -euo pipefail

M="${1:?Modül adı gerekli (ör. Finance)}"
F="${2:?Özellik (klasör) adı gerekli (ör. Cage)}"
A="${3:?Komut adı gerekli (ör. OpenDrawerCount)}"

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

if [[ ! "$A" =~ ^[A-Z][A-Za-z0-9]*$ ]]; then
  echo "Komut adı PascalCase olmalı: $A" >&2
  exit 1
fi
if [[ ! "$F" =~ ^[A-Z][A-Za-z0-9]*$ ]]; then
  echo "Özellik adı PascalCase olmalı: $F" >&2
  exit 1
fi

NS="Sgt.Modules.$M"
APP="src/Modules/$M/$NS.Application"
API="src/Modules/$M/$NS.Api"
INF="src/Modules/$M/$NS.Infrastructure"
TST="tests/Modules/$M/$NS.Tests"
for d in "$APP" "$API" "$INF" "$TST"; do
  if [ ! -d "$d" ]; then
    echo "Modül projesi yok: $d (önce build/new-module.sh $M)" >&2
    exit 1
  fi
done

LF="${F,,}"
LA="${A,,}"
DIR="$APP/$F"
OUT=("$DIR/${A}Command.cs" "$DIR/${A}Validator.cs" "$DIR/${A}Handler.cs" "$API/${A}Endpoint.cs" "$TST/${A}Tests.cs")
for f in "${OUT[@]}"; do
  if [ -e "$f" ]; then
    echo "Zaten var, üzerine yazılmaz: $f" >&2
    exit 1
  fi
done
mkdir -p "$DIR"

# 1) Komut (veri taşıyıcı)
cat > "$DIR/${A}Command.cs" <<CS
using Sgt.BuildingBlocks;

namespace $NS.Application.$F;

/// <summary>$A komutu. Id: istemcinin ürettiği idempotency anahtarı (KK5). Audit: aktör, terminal, gerekçe, correlation.</summary>
public sealed record ${A}Command(Guid Id, TenantId TenantId, string Name, AuditContext Audit);
CS

# 2) Doğrulayıcı (girdi kuralları)
cat > "$DIR/${A}Validator.cs" <<CS
using Sgt.BuildingBlocks;

namespace $NS.Application.$F;

/// <summary>$A girdisini denetler. Yeni girdi kuralı = bu sınıfa yeni bir kontrol; iş kuralı Handler'da.</summary>
public static class ${A}Validator
{
    public const int MaxNameLength = 200;

    public static Result Validate(${A}Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Id == Guid.Empty)
        {
            return new Error("$LF.$LA.id", "Kimlik (idempotency anahtarı) boş olamaz.");
        }

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            return new Error("$LF.$LA.name", "Ad boş olamaz.");
        }

        if (command.Name.Length > MaxNameLength)
        {
            return new Error("$LF.$LA.name.length", "Ad en fazla 200 karakter olabilir.");
        }

        return Result.Success();
    }
}
CS

# 3) Handler (işlev; iş kuralı ve kalıcılık buraya)
cat > "$DIR/${A}Handler.cs" <<CS
using Sgt.BuildingBlocks;

namespace $NS.Application.$F;

/// <summary>$A işlevi: önce doğrulama, sonra iş kuralı ve kalıcılık (repository + IUnitOfWork.Commit) buraya yazılır.</summary>
public sealed class ${A}Handler : ICommandHandler<${A}Command, Guid>
{
    public Task<Result<Guid>> Handle(${A}Command command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        ct.ThrowIfCancellationRequested();
        var check = ${A}Validator.Validate(command);
        if (check.IsFailure)
        {
            return Task.FromResult<Result<Guid>>(check.Error);
        }

        return Task.FromResult(Result.Success(command.Id));
    }
}
CS

# 4) Endpoint (Api) — yetki ve dilim kuralları Finance örneğiyle aynı
cat > "$API/${A}Endpoint.cs" <<CS
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Sgt.BuildingBlocks;
using Sgt.BuildingBlocks.Web;
using $NS.Application.$F;

namespace $NS.Api;

public sealed record ${A}Request(Guid Id, string Name, string ReasonCode);

/// <summary>$A uç noktası: POST /api/v1/$LF/$LA. Yetki "$LF:$LA" Identity ekran kataloğunda tanımlanmalı.</summary>
public static class ${A}Endpoint
{
    public static IEndpointRouteBuilder Map${A}Endpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/$LF/$LA", async (${A}Request body, IRequestContext request, ${A}Handler handler, CancellationToken ct) =>
            {
                var reason = ReasonCode.Create(body.ReasonCode);
                if (reason.IsFailure)
                {
                    return ResultHttpExtensions.Problem(reason.Error);
                }

                var result = await handler.Handle(new ${A}Command(body.Id, request.TenantId, body.Name, request.Audit(reason.Value)), ct);
                return result.ToHttp(id => Results.Created($"/api/v1/$LF/$LA/{id}", new { id }));
            })
            .RequireAuthorization(SgtClaims.Policy)
            .WithTags("$F")
            .RequirePermission("$LF:$LA")
            .ProducesCreatedCommand();
        return app;
    }
}
CS

# 5) Test (doğrulama + işlev)
cat > "$TST/${A}Tests.cs" <<CS
using Sgt.BuildingBlocks;
using $NS.Application.$F;

namespace $NS.Tests;

public sealed class ${A}Tests
{
    private static readonly AuditContext Audit = new(new UserId(Guid.NewGuid()), "TEST-01", ReasonCode.Of("TEST"), Guid.NewGuid());

    [Fact]
    public async Task Gecerli_komut_basarili_doner()
    {
        var handler = new ${A}Handler();
        var id = Guid.NewGuid();

        var result = await handler.Handle(new ${A}Command(id, new TenantId(Guid.NewGuid()), "Ornek", Audit), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(id, result.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Bos_ad_reddedilir(string name)
    {
        var handler = new ${A}Handler();

        var result = await handler.Handle(new ${A}Command(Guid.NewGuid(), new TenantId(Guid.NewGuid()), name, Audit), CancellationToken.None);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task Bos_kimlik_reddedilir()
    {
        var handler = new ${A}Handler();

        var result = await handler.Handle(new ${A}Command(Guid.Empty, new TenantId(Guid.NewGuid()), "Ornek", Audit), CancellationToken.None);

        Assert.True(result.IsFailure);
    }
}
CS

# 6) Tek satır enjeksiyonlar: endpoint eşlemesi (ilk "return app;") ve DI kaydı (ilk "return services;")
EPF="$API/${M}Endpoints.cs"
if [ -f "$EPF" ]; then
  awk -v call="        app.Map${A}Endpoint();" '!done && /^        return app;$/ { print call; done = 1 } { print }' "$EPF" > "$EPF.tmp" && mv "$EPF.tmp" "$EPF"
else
  echo "UYARI: $EPF yok; app.Map${A}Endpoint(); satırını endpoint eşlemesine elle ekleyin." >&2
fi

INFM="$INF/${M}InfrastructureModule.cs"
if [ -f "$INFM" ]; then
  awk -v reg="        services.AddScoped<$NS.Application.$F.${A}Handler>();" '!done && /^        return services;$/ { print reg; done = 1 } { print }' "$INFM" > "$INFM.tmp" && mv "$INFM.tmp" "$INFM"
else
  echo "UYARI: $INFM yok; ${A}Handler kaydını DI'a elle ekleyin." >&2
fi

echo "Dilim oluşturuldu: $M/$F/$A (POST /api/v1/$LF/$LA, yetki $LF:$LA)."
echo "Derleme: dotnet build Sgt.slnx   Test: dotnet test $TST"

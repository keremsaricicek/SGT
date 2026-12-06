/**
 * YALNIZCA YEREL DOĞRULAMA: Keycloak olmadan API'yi denemek için sahte OIDC yayıncısı (Docker yok).
 * Keşif + JWKS sunar; GET /token?sub=<kullanıcı GUID>&tenant=<GUID> imzalı bir erişim token'ı döner.
 * Gerçek demoda (build/demo.sh) Keycloak kullanılır; bu betik oraya gerekmez.
 * Kullanım: node demo-fake-oidc.mjs [port=8099]   (API: Authentication__Authority=http://127.0.0.1:8099/realms/sgt)
 */
import { createServer } from "node:http";
import { createSign, generateKeyPairSync } from "node:crypto";

const PORT = Number(process.argv[2] ?? 8099);
const ISSUER = `http://127.0.0.1:${PORT}/realms/sgt`;
const { publicKey, privateKey } = generateKeyPairSync("rsa", { modulusLength: 2048 });
const jwk = { ...publicKey.export({ format: "jwk" }), kid: "demo", use: "sig", alg: "RS256" };
const b64 = (v) => Buffer.from(typeof v === "string" ? v : JSON.stringify(v)).toString("base64url");

function token(sub, tenant) {
  const now = Math.floor(Date.now() / 1000);
  const head = b64({ alg: "RS256", typ: "JWT", kid: "demo" });
  const body = b64({ iss: ISSUER, aud: "sgt-api", sub, tenant_id: tenant, name: "Demo", iat: now, exp: now + 86_400 });
  const signature = createSign("RSA-SHA256").update(`${head}.${body}`).sign(privateKey).toString("base64url");
  return `${head}.${body}.${signature}`;
}

createServer((req, res) => {
  const url = new URL(req.url, ISSUER);
  const json = (body) => {
    res.setHeader("content-type", "application/json");
    res.setHeader("access-control-allow-origin", "*");
    res.end(JSON.stringify(body));
  };
  if (url.pathname.endsWith("/.well-known/openid-configuration")) {
    return json({ issuer: ISSUER, jwks_uri: `${ISSUER}/certs`, authorization_endpoint: `${ISSUER}/auth`, token_endpoint: `${ISSUER}/token` });
  }
  if (url.pathname.endsWith("/certs")) return json({ keys: [jwk] });
  if (url.pathname.endsWith("/token")) {
    return json({ access_token: token(url.searchParams.get("sub"), url.searchParams.get("tenant")) });
  }
  res.statusCode = 404;
  res.end();
}).listen(PORT, "127.0.0.1", () => process.stdout.write(`Sahte OIDC: ${ISSUER}` + "\n"));

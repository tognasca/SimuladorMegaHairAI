"""Confirma que a cobrança desligada libera uma carteira que já gastou a imagem gratuita.
Usa uma imagem mínima e a API do CI sem credencial de IA. Nenhuma imagem real é gerada.
"""
import base64
import hashlib
import json
import os
import pathlib
import subprocess
import urllib.error
import urllib.request
import uuid

base = "http://127.0.0.1:5185"
token = "abcd" * 16
carteira = hashlib.sha256(bytes.fromhex(token)).hexdigest().upper()

def sql(query):
    return subprocess.check_output(["docker", "exec", os.environ["POSTGRES_TEST_CONTAINER"],
        "psql", "-U", "postgres", "-d", "saloes_ci", "-tAc", query], text=True).strip()

sql("INSERT INTO simulador_creditos_carteira (chave, gratuito_usado, saldo) "
    f"VALUES ('{carteira}', true, 0) ON CONFLICT (chave) DO UPDATE SET gratuito_usado=true, saldo=0")
antes = int(sql("SELECT count(*) FROM simulador_piloto_evento WHERE tipo='publico'"))
png = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==")
boundary = uuid.uuid4().hex
body = (f"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"teste.png\"\r\n"
        "Content-Type: image/png\r\n\r\n").encode() + png + f"\r\n--{boundary}--\r\n".encode()
upload = urllib.request.Request(base + "/api/simulacoes/upload", data=body,
    headers={"Content-Type": "multipart/form-data; boundary=" + boundary}, method="POST")
with urllib.request.urlopen(upload) as response:
    path = response.read().decode().strip('"')

for tentativa in range(2):
    data = json.dumps({"fotoOriginalPath": path, "comprimento": "55 cm", "cor": "Castanho Escuro",
        "tipoCabelo": "Liso", "metodoMegaHair": "Fita Adesiva", "forcarNovaGeracao": True}).encode()
    req = urllib.request.Request(base + "/api/simulacoes", data=data,
        headers={"Content-Type": "application/json", "X-Simulador-Carteira": token}, method="POST")
    try:
        with urllib.request.urlopen(req) as response:
            status = response.status
    except urllib.error.HTTPError as error:
        status = error.code
    # A foto mínima é inadequada para a geração e o CI não possui chave da IA.
    assert status in (422, 500, 502), status
    depois = int(sql("SELECT count(*) FROM simulador_piloto_evento WHERE tipo='publico'"))
    assert depois == antes + tentativa + 1, "A requisição não chegou à etapa de geração."

assert sql(f"SELECT gratuito_usado::text || ':' || saldo::text FROM simulador_creditos_carteira WHERE chave='{carteira}'") == "true:0"
assert sql(f"SELECT count(*) FROM simulador_creditos_reserva WHERE carteira='{carteira}'") == "0"
print("Duas solicitações passaram pela carteira já usada com cobrança desativada, sem consumir saldo ou gratuidade.")

# Um resultado antigo de 30 cm com prompt de cabelo longo deve ser ignorado.
arquivo = uuid.uuid4().hex + ".png"
pasta_resultados = pathlib.Path("SimuladorMegaHair.Api/wwwroot/resultados")
pasta_resultados.mkdir(parents=True, exist_ok=True)
(pasta_resultados / arquivo).write_bytes(png)
foto_original = path.split("?", 1)[0].replace("'", "''")
id_antigo = str(uuid.uuid4())
sql('INSERT INTO "Simulacoes" ("Id", "FotoOriginalPath", "FotoResultadoPath", "Comprimento", '
    '"Cor", "TipoCabelo", "MetodoMegaHair", "PromptUsado", "ValorEstimado", "CriadoEm", "ProviderUtilizado") '
    f"VALUES ('{id_antigo}', '{foto_original}', 'resultados/{arquivo}', '30 cm', "
    "'Castanho Escuro', 'Liso', 'Fita Adesiva', 'legacy long hair over the shoulders and chest', "
    "1200, now(), 'OpenAI')")
data = json.dumps({"fotoOriginalPath": path, "comprimento": "30 cm", "cor": "Castanho Escuro",
    "tipoCabelo": "Liso", "metodoMegaHair": "Fita Adesiva", "forcarNovaGeracao": False}).encode()
req = urllib.request.Request(base + "/api/simulacoes", data=data,
    headers={"Content-Type": "application/json", "X-Simulador-Carteira": token}, method="POST")
try:
    with urllib.request.urlopen(req) as response:
        status = response.status
except urllib.error.HTTPError as error:
    status = error.code
assert status in (422, 500, 502), "Um resultado antigo de comprimento incorreto foi reutilizado."
assert int(sql("SELECT count(*) FROM simulador_piloto_evento WHERE tipo='publico'")) == antes + 3
print("O cache de 30 cm com prompt antigo não foi reutilizado.")

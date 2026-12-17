using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SimuladorMegaHair.Infrastructure.Data;

namespace SimuladorMegaHair.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261216030000_ExperienceCampanha")]
public sealed class ExperienceCampanha : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE experience_link ADD COLUMN bonus int NOT NULL DEFAULT 0 CHECK(bonus BETWEEN 0 AND 50),
            ADD COLUMN percentual int NOT NULL DEFAULT 0 CHECK(percentual BETWEEN 0 AND 90),
            ADD COLUMN responsavel text;
        ALTER TABLE experience_sessao ADD COLUMN convite text REFERENCES experience_link(token);
        CREATE UNIQUE INDEX experience_convite_unico ON experience_sessao(convite,whatsapp) WHERE convite IS NOT NULL;
        ALTER TABLE experience_pedido ADD COLUMN etapa text, ADD COLUMN notas varchar(1000), ADD COLUMN responsavel text,
            ADD COLUMN proxima timestamptz;
        ALTER TABLE experience_resultado ADD COLUMN parametros jsonb;
        ALTER TABLE simulador_creditos_pix ADD COLUMN desconto_cupom numeric(10,2) NOT NULL DEFAULT 0;
        CREATE INDEX experience_limpeza ON experience_resultado(expira) WHERE NOT limpo;
        CREATE INDEX experience_foto_resultado ON "Simulacoes" ("FotoResultadoPath");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve campanhas e histórico financeiro.");
}

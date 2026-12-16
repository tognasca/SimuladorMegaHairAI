using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SimuladorMegaHair.Infrastructure.Data;

namespace SimuladorMegaHair.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261216020000_ExperienceValidade")]
public sealed class ExperienceValidade : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE experience_resultado ADD COLUMN limpo boolean NOT NULL DEFAULT false;
        ALTER TABLE simulador_creditos_pix
            ADD COLUMN restantes int NOT NULL DEFAULT 0 CHECK(restantes>=0 AND restantes<=creditos),
            ADD COLUMN expira_creditos timestamptz,
            ADD COLUMN consulta_em timestamptz;
        CREATE INDEX experience_vencimentos ON simulador_creditos_pix(expira_creditos) WHERE restantes>0;
        ALTER TABLE simulador_creditos_reserva ADD COLUMN pedido uuid REFERENCES simulador_creditos_pix(id);
        CREATE FUNCTION experience_estornar() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE retirar integer;
        BEGIN
          IF NEW.estorno>OLD.estorno AND OLD.restantes>0 THEN
            retirar := least(OLD.restantes,
                floor(NEW.estorno*NEW.creditos/NEW.valor)::int - floor(OLD.estorno*OLD.creditos/OLD.valor)::int);
            NEW.restantes := OLD.restantes-retirar;
            UPDATE simulador_creditos_carteira SET saldo=greatest(0,saldo-retirar) WHERE chave=NEW.carteira;
          END IF;
          RETURN NEW;
        END $$;
        CREATE TRIGGER experience_estorno BEFORE UPDATE OF estorno ON simulador_creditos_pix
          FOR EACH ROW EXECUTE FUNCTION experience_estornar();
        CREATE TABLE experience_outbox (
            id uuid PRIMARY KEY, protocolo uuid NOT NULL REFERENCES experience_pedido(id),
            tipo text NOT NULL, tentativas int NOT NULL DEFAULT 0, proxima timestamptz NOT NULL DEFAULT now(),
            enviado timestamptz, UNIQUE(protocolo,tipo)
        );
        CREATE INDEX experience_fila ON experience_outbox(proxima) WHERE enviado IS NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Reverta a aplicação preservando o histórico.");
}

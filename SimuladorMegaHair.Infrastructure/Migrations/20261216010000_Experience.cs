using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SimuladorMegaHair.Infrastructure.Data;

namespace SimuladorMegaHair.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261216010000_Experience")]
public sealed class Experience : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE experience_config (
            salao uuid PRIMARY KEY REFERENCES saas_saloes(id),
            automatico boolean NOT NULL DEFAULT true,
            promocao boolean NOT NULL DEFAULT false,
            dias integer NOT NULL DEFAULT 30 CHECK(dias BETWEEN 1 AND 365),
            horas integer NOT NULL DEFAULT 72 CHECK(horas BETWEEN 1 AND 720)
        );
        CREATE TABLE experience_evento (
            id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
            salao uuid NOT NULL REFERENCES saas_saloes(id),
            instante timestamptz NOT NULL DEFAULT now(), autor text NOT NULL,
            tipo text NOT NULL, referencia uuid, detalhe text
        );
        CREATE INDEX experience_evento_salao ON experience_evento(salao, instante);
        CREATE TABLE experience_pacote (
            salao uuid NOT NULL REFERENCES saas_saloes(id), codigo int NOT NULL,
            nome varchar(60) NOT NULL, preco numeric(10,2) NOT NULL CHECK(preco>0),
            quantidade int NOT NULL CHECK(quantidade BETWEEN 1 AND 50),
            ativo boolean NOT NULL DEFAULT true, promocao boolean NOT NULL DEFAULT true,
            PRIMARY KEY(salao,codigo)
        );
        INSERT INTO experience_pacote(salao,codigo,nome,preco,quantidade)
        SELECT id,codigo,pacotes.nome,preco,quantidade FROM saas_saloes CROSS JOIN
        (VALUES (1,'Experimente',9.90,1),(2,'Transformação',14.90,3),(3,'Experience VIP',24.90,5))
        AS pacotes(codigo,nome,preco,quantidade);
        CREATE TABLE experience_link (
            token text PRIMARY KEY, salao uuid NOT NULL REFERENCES saas_saloes(id),
            origem varchar(80) NOT NULL, expira timestamptz NOT NULL, limite integer NOT NULL CHECK(limite>0),
            usos integer NOT NULL DEFAULT 0, revogado boolean NOT NULL DEFAULT false
        );
        CREATE TABLE experience_sessao (
            carteira text PRIMARY KEY, salao uuid NOT NULL REFERENCES saas_saloes(id),
            nome varchar(60) NOT NULL, whatsapp varchar(15) NOT NULL, origem varchar(80) NOT NULL,
            aceite timestamptz NOT NULL DEFAULT now(), versao text NOT NULL DEFAULT '2027-1'
        );
        CREATE TABLE experience_resultado (
            simulacao uuid PRIMARY KEY, carteira text NOT NULL REFERENCES experience_sessao(carteira),
            expira timestamptz NOT NULL, valor numeric(12,2), excluido boolean NOT NULL DEFAULT false
        );
        CREATE INDEX experience_historico ON experience_resultado(carteira,expira);
        CREATE TABLE experience_pedido (
            id uuid PRIMARY KEY, simulacao uuid NOT NULL UNIQUE REFERENCES experience_resultado(simulacao),
            solicitado timestamptz NOT NULL DEFAULT now(), enviado timestamptz,
            valor numeric(12,2) CHECK(valor>0), manual boolean NOT NULL,
            agenda boolean NOT NULL DEFAULT false, contratado timestamptz, desconto numeric(10,2)
        );
        ALTER TABLE simulador_creditos_pix
            ADD COLUMN salao uuid REFERENCES saas_saloes(id),
            ADD COLUMN pacote int, ADD COLUMN beneficio_dias int,
            ADD COLUMN validade timestamptz, ADD COLUMN estorno numeric(10,2) NOT NULL DEFAULT 0,
            ADD COLUMN resgate uuid UNIQUE REFERENCES experience_pedido(id),
            ADD COLUMN estado text NOT NULL DEFAULT 'pending';
        UPDATE simulador_creditos_pix SET estado='approved' WHERE liberado;
        CREATE INDEX experience_pix ON simulador_creditos_pix(salao,carteira,validade);
        CREATE TABLE experience_movimento (
            id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
            carteira text NOT NULL, instante timestamptz NOT NULL DEFAULT now(),
            quantidade integer NOT NULL, saldo integer NOT NULL
        );
        CREATE FUNCTION experience_saldo() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE anterior integer := CASE WHEN TG_OP='INSERT' THEN 0 ELSE OLD.saldo END;
        BEGIN
            IF NEW.saldo <> anterior THEN
                INSERT INTO experience_movimento(carteira,quantidade,saldo)
                VALUES(NEW.chave,NEW.saldo-anterior,NEW.saldo);
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER experience_mov AFTER INSERT OR UPDATE OF saldo ON simulador_creditos_carteira
            FOR EACH ROW EXECUTE FUNCTION experience_saldo();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve o histórico financeiro. Reverta a aplicação mantendo o esquema aditivo.");
}

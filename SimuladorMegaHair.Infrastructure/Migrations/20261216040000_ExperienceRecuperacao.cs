using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SimuladorMegaHair.Infrastructure.Data;

namespace SimuladorMegaHair.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261216040000_ExperienceRecuperacao")]
public sealed class ExperienceRecuperacao : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE experience_recuperacao (
            carteira text PRIMARY KEY REFERENCES experience_sessao(carteira),
            codigo text UNIQUE NOT NULL, conteudo text NOT NULL, expira timestamptz NOT NULL
        );
        CREATE INDEX experience_codigo_expira ON experience_recuperacao(expira);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Reverta a aplicação mantendo o esquema.");
}

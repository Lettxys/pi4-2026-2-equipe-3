using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace System.Api.Migrations
{
    /// <inheritdoc />
    public partial class SimplificarModeloBanco : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_processo_quiz_quiz_id",
                table: "processo");

            migrationBuilder.DropIndex(
                name: "ix_processo_quiz_id",
                table: "processo");

            migrationBuilder.DropColumn(
                name: "quiz_id",
                table: "processo");

            migrationBuilder.DropTable(
                name: "etapa_acao");

            migrationBuilder.DropTable(
                name: "quiz_resposta");

            migrationBuilder.DropTable(
                name: "token_redefinicao_senha");

            migrationBuilder.DropTable(
                name: "quiz");

            migrationBuilder.DropCheckConstraint(
                name: "ck_documento_data",
                table: "documento");

            migrationBuilder.AlterColumn<string>(
                name: "parentesco",
                table: "condutor_autorizado",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(15)",
                oldMaxLength: 15);

            migrationBuilder.AlterColumn<string>(
                name: "nome",
                table: "condutor_autorizado",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(150)",
                oldMaxLength: 150);

            migrationBuilder.AlterColumn<string>(
                name: "cpf",
                table: "condutor_autorizado",
                type: "character(11)",
                fixedLength: true,
                maxLength: 11,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character(11)",
                oldFixedLength: true,
                oldMaxLength: 11);

            migrationBuilder.AlterColumn<string>(
                name: "cnh_numero",
                table: "condutor_autorizado",
                type: "character(11)",
                fixedLength: true,
                maxLength: 11,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character(11)",
                oldFixedLength: true,
                oldMaxLength: 11);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "quiz_id",
                table: "processo",
                type: "bigint",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "parentesco",
                table: "condutor_autorizado",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(15)",
                oldMaxLength: 15,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "nome",
                table: "condutor_autorizado",
                type: "character varying(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(150)",
                oldMaxLength: 150,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "cpf",
                table: "condutor_autorizado",
                type: "character(11)",
                fixedLength: true,
                maxLength: 11,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character(11)",
                oldFixedLength: true,
                oldMaxLength: 11,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "cnh_numero",
                table: "condutor_autorizado",
                type: "character(11)",
                fixedLength: true,
                maxLength: 11,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character(11)",
                oldFixedLength: true,
                oldMaxLength: 11,
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_documento_data",
                table: "documento",
                sql: "data_emissao IS NOT NULL OR data_validade IS NOT NULL");

            migrationBuilder.CreateTable(
                name: "etapa_acao",
                columns: table => new
                {
                    etapa_id = table.Column<short>(type: "smallint", nullable: false),
                    ordem = table.Column<short>(type: "smallint", nullable: false),
                    descricao = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_etapa_acao", x => new { x.etapa_id, x.ordem });
                    table.ForeignKey(
                        name: "fk_etapa_acao_etapa_etapa_id",
                        column: x => x.etapa_id,
                        principalTable: "etapa",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quiz",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    usuario_id = table.Column<long>(type: "bigint", nullable: true),
                    token_anonimo = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo_perfil = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    tipo_deficiencia = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    elegivel = table.Column<bool>(type: "boolean", nullable: true),
                    consentimento_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    vinculado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quiz", x => x.id);
                    table.CheckConstraint("ck_quiz_tipo_deficiencia", "tipo_deficiencia IN ('PHYSICAL', 'VISUAL', 'HEARING', 'INTELLECTUAL', 'AUTISM', 'DOWN_SYNDROME')");
                    table.CheckConstraint("ck_quiz_tipo_perfil", "tipo_perfil IN ('PCD_DRIVER', 'PCD_NON_DRIVER')");
                    table.ForeignKey(
                        name: "fk_quiz_usuario_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "token_redefinicao_senha",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    usuario_id = table.Column<long>(type: "bigint", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    expira_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    usado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_token_redefinicao_senha", x => x.id);
                    table.ForeignKey(
                        name: "fk_token_redefinicao_senha_usuario_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quiz_resposta",
                columns: table => new
                {
                    quiz_id = table.Column<long>(type: "bigint", nullable: false),
                    codigo_pergunta = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    resposta = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quiz_resposta", x => new { x.quiz_id, x.codigo_pergunta });
                    table.ForeignKey(
                        name: "fk_quiz_resposta_quiz_quiz_id",
                        column: x => x.quiz_id,
                        principalTable: "quiz",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_processo_quiz_id",
                table: "processo",
                column: "quiz_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quiz_token_anonimo",
                table: "quiz",
                column: "token_anonimo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quiz_usuario_id",
                table: "quiz",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ix_token_redefinicao_senha_token_hash",
                table: "token_redefinicao_senha",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_token_redefinicao_senha_usuario_id",
                table: "token_redefinicao_senha",
                column: "usuario_id");

            migrationBuilder.AddForeignKey(
                name: "fk_processo_quiz_quiz_id",
                table: "processo",
                column: "quiz_id",
                principalTable: "quiz",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}

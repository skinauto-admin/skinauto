using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SkinAuto.Client.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "profiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    LastViewedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    TradesCleared = table.Column<bool>(type: "INTEGER", nullable: false),
                    DeletionRequestedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    Language = table.Column<string>(type: "TEXT", nullable: false),
                    VerboseActivity = table.Column<bool>(type: "INTEGER", nullable: false),
                    ActivityCollapsed = table.Column<bool>(type: "INTEGER", nullable: false),
                    DryRun = table.Column<bool>(type: "INTEGER", nullable: false),
                    NotificationsEnabled = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    KeepRunningOnClose = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: true),
                    OnboardingDismissed = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_settings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "steam_item_facts",
                columns: table => new
                {
                    AppId = table.Column<int>(type: "INTEGER", nullable: false),
                    MarketHashName = table.Column<string>(type: "TEXT", nullable: false),
                    BucketGroupId = table.Column<string>(type: "TEXT", nullable: false),
                    Filters = table.Column<string>(type: "TEXT", nullable: false),
                    Commodity = table.Column<bool>(type: "INTEGER", nullable: false),
                    IconUrl = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_steam_item_facts", x => new { x.AppId, x.MarketHashName });
                });

            migrationBuilder.CreateTable(
                name: "tm_name_ids",
                columns: table => new
                {
                    Game = table.Column<string>(type: "TEXT", nullable: false),
                    NameId = table.Column<long>(type: "INTEGER", nullable: false),
                    MarketHashName = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tm_name_ids", x => new { x.Game, x.NameId });
                });

            migrationBuilder.CreateTable(
                name: "buy_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Operator = table.Column<string>(type: "TEXT", nullable: false),
                    OperatorRef = table.Column<string>(type: "TEXT", nullable: true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    MarketHashName = table.Column<string>(type: "TEXT", nullable: false),
                    Phase = table.Column<string>(type: "TEXT", nullable: true),
                    MarketLink = table.Column<string>(type: "TEXT", nullable: true),
                    Currency = table.Column<string>(type: "TEXT", nullable: false),
                    BasePrice = table.Column<decimal>(type: "TEXT", nullable: false),
                    MaxPrice = table.Column<decimal>(type: "TEXT", nullable: false),
                    Capped = table.Column<bool>(type: "INTEGER", nullable: false),
                    Undercut = table.Column<bool>(type: "INTEGER", nullable: false),
                    PriceStep = table.Column<decimal>(type: "TEXT", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    SnipeEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    SnipePrice = table.Column<decimal>(type: "TEXT", nullable: false),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    ActiveSince = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    OwnerProfileId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_buy_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_buy_items_profiles_OwnerProfileId",
                        column: x => x.OwnerProfileId,
                        principalTable: "profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "delivery_attempt",
                columns: table => new
                {
                    AssetId = table.Column<long>(type: "INTEGER", nullable: false),
                    OwnerProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TradeOfferId = table.Column<string>(type: "TEXT", nullable: true),
                    SentAt = table.Column<long>(type: "INTEGER", nullable: true),
                    Confirmed = table.Column<bool>(type: "INTEGER", nullable: false),
                    RefusedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_delivery_attempt", x => new { x.OwnerProfileId, x.AssetId });
                    table.ForeignKey(
                        name: "FK_delivery_attempt_profiles_OwnerProfileId",
                        column: x => x.OwnerProfileId,
                        principalTable: "profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "protected_secrets",
                columns: table => new
                {
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    OwnerProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Ciphertext = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_protected_secrets", x => new { x.OwnerProfileId, x.Name });
                    table.ForeignKey(
                        name: "FK_protected_secrets_profiles_OwnerProfileId",
                        column: x => x.OwnerProfileId,
                        principalTable: "profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "purchase_logs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Operator = table.Column<string>(type: "TEXT", nullable: true),
                    OperatorRef = table.Column<string>(type: "TEXT", nullable: true),
                    MarketHashName = table.Column<string>(type: "TEXT", nullable: false),
                    Price = table.Column<decimal>(type: "TEXT", nullable: false),
                    Currency = table.Column<string>(type: "TEXT", nullable: true),
                    CustomId = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Stage = table.Column<string>(type: "TEXT", nullable: true),
                    Count = table.Column<int>(type: "INTEGER", nullable: true),
                    MarketItemId = table.Column<long>(type: "INTEGER", nullable: true),
                    Timestamp = table.Column<long>(type: "INTEGER", nullable: false),
                    OwnerProfileId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_logs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_purchase_logs_profiles_OwnerProfileId",
                        column: x => x.OwnerProfileId,
                        principalTable: "profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sell_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Operator = table.Column<string>(type: "TEXT", nullable: false),
                    OperatorRef = table.Column<string>(type: "TEXT", nullable: true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    MarketHashName = table.Column<string>(type: "TEXT", nullable: false),
                    Phase = table.Column<string>(type: "TEXT", nullable: true),
                    MarketLink = table.Column<string>(type: "TEXT", nullable: true),
                    Currency = table.Column<string>(type: "TEXT", nullable: false),
                    BasePrice = table.Column<decimal>(type: "TEXT", nullable: false),
                    MinPrice = table.Column<decimal>(type: "TEXT", nullable: false),
                    Capped = table.Column<bool>(type: "INTEGER", nullable: false),
                    Undercut = table.Column<bool>(type: "INTEGER", nullable: false),
                    PriceStep = table.Column<decimal>(type: "TEXT", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    ListedSince = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    OwnerProfileId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sell_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_sell_items_profiles_OwnerProfileId",
                        column: x => x.OwnerProfileId,
                        principalTable: "profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "steam_authenticator",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    OwnerProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SteamId = table.Column<ulong>(type: "INTEGER", nullable: false),
                    Linked = table.Column<bool>(type: "INTEGER", nullable: false),
                    BackupsAcknowledged = table.Column<bool>(type: "INTEGER", nullable: false),
                    LinkedAtUtc = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_steam_authenticator", x => new { x.OwnerProfileId, x.Id });
                    table.ForeignKey(
                        name: "FK_steam_authenticator_profiles_OwnerProfileId",
                        column: x => x.OwnerProfileId,
                        principalTable: "profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "steam_market_config",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    OwnerProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Currency = table.Column<string>(type: "TEXT", nullable: true),
                    PollIntervalSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    RepriceHysteresisPercent = table.Column<decimal>(type: "TEXT", nullable: false, defaultValue: 2m),
                    ConsentAcceptedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_steam_market_config", x => new { x.OwnerProfileId, x.Id });
                    table.ForeignKey(
                        name: "FK_steam_market_config_profiles_OwnerProfileId",
                        column: x => x.OwnerProfileId,
                        principalTable: "profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tm_config",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    OwnerProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Currency = table.Column<string>(type: "TEXT", nullable: true),
                    PollIntervalSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    LiveFeedEnabled = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tm_config", x => new { x.OwnerProfileId, x.Id });
                    table.ForeignKey(
                        name: "FK_tm_config_profiles_OwnerProfileId",
                        column: x => x.OwnerProfileId,
                        principalTable: "profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trade_log",
                columns: table => new
                {
                    TradeOfferId = table.Column<string>(type: "TEXT", nullable: false),
                    OwnerProfileId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: true),
                    Headline = table.Column<string>(type: "TEXT", nullable: true),
                    Summary = table.Column<string>(type: "TEXT", nullable: true),
                    Icon = table.Column<string>(type: "TEXT", nullable: true),
                    Partner = table.Column<string>(type: "TEXT", nullable: true),
                    Direction = table.Column<string>(type: "TEXT", nullable: true),
                    Operator = table.Column<string>(type: "TEXT", nullable: true),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Resolution = table.Column<string>(type: "TEXT", nullable: true),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trade_log", x => new { x.OwnerProfileId, x.TradeOfferId });
                    table.ForeignKey(
                        name: "FK_trade_log_profiles_OwnerProfileId",
                        column: x => x.OwnerProfileId,
                        principalTable: "profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_buy_items_Operator_MarketHashName",
                table: "buy_items",
                columns: new[] { "Operator", "MarketHashName" });

            migrationBuilder.CreateIndex(
                name: "IX_buy_items_OwnerProfileId",
                table: "buy_items",
                column: "OwnerProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_profiles_Name",
                table: "profiles",
                column: "Name",
                unique: true,
                filter: "\"DeletionRequestedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_logs_OwnerProfileId",
                table: "purchase_logs",
                column: "OwnerProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_sell_items_OwnerProfileId_Operator_MarketHashName_OperatorRef",
                table: "sell_items",
                columns: new[] { "OwnerProfileId", "Operator", "MarketHashName", "OperatorRef" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tm_name_ids_MarketHashName",
                table: "tm_name_ids",
                column: "MarketHashName");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "buy_items");

            migrationBuilder.DropTable(
                name: "delivery_attempt");

            migrationBuilder.DropTable(
                name: "protected_secrets");

            migrationBuilder.DropTable(
                name: "purchase_logs");

            migrationBuilder.DropTable(
                name: "sell_items");

            migrationBuilder.DropTable(
                name: "settings");

            migrationBuilder.DropTable(
                name: "steam_authenticator");

            migrationBuilder.DropTable(
                name: "steam_item_facts");

            migrationBuilder.DropTable(
                name: "steam_market_config");

            migrationBuilder.DropTable(
                name: "tm_config");

            migrationBuilder.DropTable(
                name: "tm_name_ids");

            migrationBuilder.DropTable(
                name: "trade_log");

            migrationBuilder.DropTable(
                name: "profiles");
        }
    }
}

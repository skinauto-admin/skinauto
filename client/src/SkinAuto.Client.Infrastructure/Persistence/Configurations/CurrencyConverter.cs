using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Infrastructure.Persistence.Configurations;

// Applied by convention (ClientDbContext.ConfigureConventions): a Currency property that missed its converter would be
// mapped as an owned entity in a table of its own.
internal sealed class CurrencyConverter() : ValueConverter<Currency, string>(c => c.Code, s => Currency.FromCode(s));
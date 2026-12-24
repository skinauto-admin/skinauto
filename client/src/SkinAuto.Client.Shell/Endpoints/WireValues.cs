using System.ComponentModel.DataAnnotations;

namespace SkinAuto.Client.Shell.Endpoints;

// The words a response field can hold, carried into the generated client as a union (see OpenApiConfiguration). Named
// for the fields that recur; a one-off field lists its words in place.
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
internal sealed class OperatorNameAttribute() : AllowedValuesAttribute("steam", "tm");

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
internal sealed class OperatorStatusNameAttribute() : AllowedValuesAttribute("not_set_up", "needs_attention", "paused", "ready", "checking");
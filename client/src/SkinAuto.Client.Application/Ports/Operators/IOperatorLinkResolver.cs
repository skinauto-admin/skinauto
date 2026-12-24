using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Ports.Operators;

// For a venue whose links do not name the item. Steam's updated marketplace addresses a grouped page by an opaque id, with
// the wear carried as a filter in the query string, and the user's clipboard holds nothing better - so turning that link
// into an item means asking the venue, which IOperator.Parse cannot do because it is synchronous.
//
// Optional, like every other capability here: a venue whose links name the item implements nothing and Parse stays the
// whole story.
public interface IOperatorLinkResolver
{
    // Null for a link this venue cannot turn into exactly one item - including one of its own links that names a group
    // holding several. The caller falls back to Parse, whose refusal message explains what is wrong with it.
    Task<ItemRef?> ResolveLinkAsync(Uri itemLink, CancellationToken cancellationToken = default);
}
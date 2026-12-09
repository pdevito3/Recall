// Each type in this file is a fixture for FeatureShapeTests. Each one breaks a rule of the feature shape. The clean
// feature is Features/GetThing/GetThing.cs. Do not fix the violations.

namespace Recall.ArchitectureFixtures.Domain.Things.Features
{
    using Recall.Server.Domain.Users;
    using MediatR;

    public static class ListThings
    {
        public sealed record Request : IRequest<int>;

        public class Handler : IRequestHandler<Request, int>
        {
            public Task<int> Handle(Request request, CancellationToken cancellationToken) => Task.FromResult(0);
        }
    }

    public static class LoadThing
    {
        public sealed record Query(string Id) : IRequest<User>;

        public sealed class LoadThingHandler : IRequestHandler<Query, User>
        {
            public Task<User> Handle(Query request, CancellationToken cancellationToken) => throw new NotSupportedException();
        }
    }
}

namespace Recall.ArchitectureFixtures.Domain.Things
{
    using FluentValidation;
    using MediatR;

    public sealed record LooseRequest : IRequest<int>;

    public sealed class HandlerOutsideAFeature : IRequestHandler<LooseRequest, int>
    {
        public Task<int> Handle(LooseRequest request, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    public sealed class ThingValidator : AbstractValidator<string>;

    public interface IRule;

    public sealed class ThingRuleRegistry;
}

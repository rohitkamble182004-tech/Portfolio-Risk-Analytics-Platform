using FluentAssertions;
using PortfolioRisk.Domain.Common;
using Xunit;

namespace PortfolioRisk.Domain.Tests;

public sealed class EntityTests
{
    [Fact]
    public void Entity_assigns_non_empty_UUID_and_DomainException_carries_stable_code()
    {
        var entity = new TestEntity();
        var exception = new DomainException("invalid", "domain_invalid");

        entity.Id.Should().NotBe(Guid.Empty);
        exception.ErrorCode.Should().Be("domain_invalid");
        exception.Message.Should().Be("invalid");
    }

    private sealed class TestEntity : Entity;
}

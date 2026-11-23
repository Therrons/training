using FluentAssertions;
using fraud_poc_project.Services;
using fraud_poc_project_buss.Dto;
using fraud_poc_project_buss.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace fraud_poc_project.Tests.Services
{
    public class ReferenceDataCacheTests
    {
        private static ReferenceDataCache NewCache() => new(NullLogger<ReferenceDataCache>.Instance);

        [Fact]
        public async Task LoadAsync_LoadsRolesAndLogins()
        {
            var repository = new Mock<IFraudRepository>();
            repository.Setup(r => r.GetRoleResultsAsync()).ReturnsAsync(new List<Roles>
            {
                new() { RoleId = 1, RoleName = "Admin" },
                new() { RoleId = 2, RoleName = "Analyst" }
            });
            repository.Setup(r => r.GetUsersResultsAsync()).ReturnsAsync(new List<Logins>
            {
                new() { UserserName = "fraud-analyst", PassWord = "hash", RoleId = 2 }
            });

            var cache = NewCache();
            await cache.LoadAsync(repository.Object);

            cache.Roles.Should().HaveCount(2);
            cache.Logins.Should().HaveCount(1);
            cache.LoginsLoadedFromDatabase.Should().BeTrue();
        }

        [Fact]
        public async Task LoadAsync_WhenNoLoginsExist_LeavesLoginsUnloaded()
        {
            var repository = new Mock<IFraudRepository>();
            repository.Setup(r => r.GetRoleResultsAsync()).ReturnsAsync(new List<Roles>());
            repository.Setup(r => r.GetUsersResultsAsync()).ReturnsAsync(new List<Logins>());

            var cache = NewCache();
            await cache.LoadAsync(repository.Object);

            cache.LoginsLoadedFromDatabase.Should().BeFalse("an empty table must fall back to the configured credentials");
        }

        [Fact]
        public async Task LoadAsync_WhenTheLoginQueryFails_DoesNotThrowAndLeavesLoginsUnloaded()
        {
            var repository = new Mock<IFraudRepository>();
            repository.Setup(r => r.GetRoleResultsAsync()).ReturnsAsync(new List<Roles>());
            repository.Setup(r => r.GetUsersResultsAsync()).ThrowsAsync(new InvalidOperationException("database down"));

            var cache = NewCache();
            var act = () => cache.LoadAsync(repository.Object);

            await act.Should().NotThrowAsync();
            cache.LoginsLoadedFromDatabase.Should().BeFalse();
        }

        [Fact]
        public async Task LoadAsync_WhenTheRoleQueryFails_StillLoadsLogins()
        {
            var repository = new Mock<IFraudRepository>();
            repository.Setup(r => r.GetRoleResultsAsync()).ThrowsAsync(new InvalidOperationException("database down"));
            repository.Setup(r => r.GetUsersResultsAsync()).ReturnsAsync(new List<Logins>
            {
                new() { UserserName = "fraud-analyst", PassWord = "hash", RoleId = 2 }
            });

            var cache = NewCache();
            await cache.LoadAsync(repository.Object);

            cache.Roles.Should().BeEmpty();
            cache.LoginsLoadedFromDatabase.Should().BeTrue();
        }

        [Fact]
        public async Task GetRoleNamesForUsername_ReturnsTheRoleLinkedToTheLogin()
        {
            var repository = new Mock<IFraudRepository>();
            repository.Setup(r => r.GetRoleResultsAsync()).ReturnsAsync(new List<Roles>
            {
                new() { RoleId = 2, RoleName = "Analyst" }
            });
            repository.Setup(r => r.GetUsersResultsAsync()).ReturnsAsync(new List<Logins>
            {
                new() { UserserName = "fraud-analyst", PassWord = "hash", RoleId = 2 }
            });
            var cache = NewCache();
            await cache.LoadAsync(repository.Object);

            cache.GetRoleNamesForUsername("fraud-analyst").Should().Equal("Analyst");
        }

        [Fact]
        public async Task GetRoleNamesForUsername_UnknownUser_ReturnsEmpty()
        {
            var repository = new Mock<IFraudRepository>();
            repository.Setup(r => r.GetRoleResultsAsync()).ReturnsAsync(new List<Roles>());
            repository.Setup(r => r.GetUsersResultsAsync()).ReturnsAsync(new List<Logins>
            {
                new() { UserserName = "fraud-analyst", PassWord = "hash", RoleId = 2 }
            });
            var cache = NewCache();
            await cache.LoadAsync(repository.Object);

            cache.GetRoleNamesForUsername("nobody").Should().BeEmpty();
        }

        [Fact]
        public async Task GetRoleNamesForUsername_WhenTheRoleRowIsMissing_ReturnsEmpty()
        {
            var repository = new Mock<IFraudRepository>();
            repository.Setup(r => r.GetRoleResultsAsync()).ReturnsAsync(new List<Roles>());
            repository.Setup(r => r.GetUsersResultsAsync()).ReturnsAsync(new List<Logins>
            {
                new() { UserserName = "fraud-analyst", PassWord = "hash", RoleId = 2 }
            });
            var cache = NewCache();
            await cache.LoadAsync(repository.Object);

            cache.GetRoleNamesForUsername("fraud-analyst").Should().BeEmpty();
        }
    }
}

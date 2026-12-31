using Dapper;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class CostCategoriesRepo : RepoBase, ICostCategoriesRepo
    {

        public CostCategoriesRepo(UnitOfWork uow, ILogger<CostCategoriesRepo> logger)
         : base(uow, logger)
        {
            Logger.LogInformation("CostCategoriesRepo instantiated");
        }

        public async Task<List<Category>> GetCategoriesForOrg(int activeOrgId, CancellationToken ct)
        {
            var parameters = new { OrgId = activeOrgId };
            var sql = @"SELECT
                    costcategories.*
                    ,orgs.*
                    ,aspnetusers.id, aspnetusers.firstnames, aspnetusers.lastname
                    FROM costcategories
                    INNER JOIN orgs ON orgs.id = costcategories.orgid
                    INNER JOIN aspnetusers ON aspnetusers.id = costcategories.appuserid
                    WHERE costcategories.orgid = @OrgId
                    ORDER BY costcategories.name;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return (await Connection.QueryAsync<Category, Org, ApplicationUser, Category>(command, (category, org, appUser) =>
            {
                category.Org = org;
                category.User = appUser;
                return category;
            })).ToList();
        }

        public async Task<Category?> GetCategory(int categoryId, CancellationToken ct)
        {
            var parameters = new { Id = categoryId };
            var sql = @"SELECT
                        costcategories.*
                        ,orgs.*
                        ,aspnetusers.id, aspnetusers.firstnames, aspnetusers.lastname
                        FROM costcategories
                        INNER JOIN orgs ON orgs.id = costcategories.orgid
                        INNER JOIN aspnetusers ON aspnetusers.id = costcategories.appuserid
                        WHERE costcategories.id = @Id;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return (await Connection.QueryAsync<Category, Org, ApplicationUser, Category>(command, (category, org, appUser) =>
            {
                category.User = appUser;
                category.Org = org;
                return category;
            })).FirstOrDefault();
        }

        public async Task<int> SaveCategory(Category category, CancellationToken ct)
        {
            if (category == null)
            {
                return 0;
            }

            var parameters = new { category.Name, category.Description, AppUserId = category.AppUserID, OrgId = category.OrgID };
            var sql = @"INSERT INTO costcategories (name, description, appuserid, orgid)
                        SELECT @Name, @Description, @AppUserId, @OrgId;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return await Connection.ExecuteAsync(command);
        }

        public async Task<int> UpdateCategory(Category category, CancellationToken ct)
        {
            if (category == null)
            {
                return 0;
            }

            // We don't want to change the existing Org or User.
            var parameters = new { Id = category.ID, category.Name, category.Description };
            var sql = @"UPDATE costcategories
                        SET name = @Name, description = @Description
                        WHERE id = @Id;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return await Connection.ExecuteAsync(command);
        }

        public async Task<int> DeleteCategory(Category category, CancellationToken ct)
        {
            if (category == null)
            {
                return 0;
            }

            var parameters = new { Id = category.ID };
            var sql = @"DELETE FROM costcategories WHERE id = @Id;";

            var command = new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct,
                transaction: Transaction
            );

            return await Connection.ExecuteAsync(command);
        }
    }
}

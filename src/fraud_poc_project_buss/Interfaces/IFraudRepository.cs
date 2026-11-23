using fraud_poc_project_buss.Dto;

namespace fraud_poc_project_buss.Interfaces
{
    public interface IFraudRepository
    {
        Task<long> SaveFraudEvaluationAsync(FraudEventRecord result);

        Task SaveDBDltErrorAsync(string topic, string messageData, string error);

        Task<IEnumerable<FraudEventRecord>> QueryFraudEventsAsync(FraudQueryDto query);

        Task<IEnumerable<FraudRuleSetRecord>> GetRuleResultsForEventAsync(long fraudEventId);

        Task<IEnumerable<Roles>> GetRoleResultsAsync();

        Task<IEnumerable<Logins>> GetUsersResultsAsync();
    }
}

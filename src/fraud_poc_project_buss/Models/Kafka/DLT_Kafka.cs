using System.ComponentModel.DataAnnotations;

namespace fraud_poc_project_buss.Models.Kafka
{
    public class DLT_Kafka
    {
        public int Id { get; set; }
        public string Topic_Data { get; set; } = string.Empty;
        public string Topic_Schema { get; set; } = string.Empty;

        [Required(ErrorMessage = "Topic Name cannot be emptpy")]
        public string Topic_Name { get; set; } = string.Empty;

        [Required(ErrorMessage = "Topic DLT Name cannot be emptpy")]
        public string Topic_DLT_Name { get; set; } = string.Empty;
        public string MessageData { get; set; } = string.Empty;

        [Required(ErrorMessage = "Error Reason for logging to DLT must be specified")]
        public string Error { get; set; } = string.Empty;
        public DateTime TimeLogged { get; set; }
    }
}

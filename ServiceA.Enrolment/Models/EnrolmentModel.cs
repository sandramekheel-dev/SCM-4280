namespace ServiceA.Enrolment.Models;
public class EnrolmentModel
{
    public int Id { get; set; }
    public string TeamId { get; set; } = string.Empty;
    public string CourseId { get; set; } = string.Empty;
    public string ResourceId { get; set; } = string.Empty;
    public int Seats { get; set; }
    public bool IsActive { get; set; } = true;
}

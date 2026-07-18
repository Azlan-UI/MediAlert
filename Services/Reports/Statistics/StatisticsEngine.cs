using System;
using System.Collections.Generic;
using System.Linq;
using MediAlert.Constants;
using MediAlert.DTOs.Compliance;
using MediAlert.Models;

namespace MediAlert.Services.Reports.Statistics;

public sealed class StatisticsEngine : IStatisticsEngine
{
	// Stable key: MedicationId + ScheduledDate + ScheduledTime
	// This survives medicine edits that retire old DoseScheduleIds and create new ones.
	private sealed record StableKey(Guid MedicationId, DateOnly ScheduledDate, TimeOnly ScheduledTime);

	private sealed record ExpectedDose(Guid MedicationId, string DrugName, Guid DoseScheduleId, DateOnly ScheduledDate, TimeOnly ScheduledTime);

	public ComplianceReportResponse CalculateCompliance(Guid patientId, DateOnly startDate, DateOnly endDate, List<IntakeLog> logs, List<Medication> medications)
	{
		List<ExpectedDose> source = BuildExpectedDoses(medications, startDate, endDate);

		// Build a lookup keyed by (MedicationId, ScheduledDate, ScheduledTime) — stable across medicine edits.
		// IntakeLog.DoseSchedule.MedicationId gives us the medication link even for old (inactive) schedules.
		var stableLookup = logs
			.Where(log => log.DoseSchedule != null)
			.GroupBy(log => new StableKey(log.DoseSchedule.MedicationId, log.ScheduledDate, log.ScheduledTime))
			.ToDictionary(g => g.Key, g => g.OrderByDescending(log => log.LoggedAt).First());

		List<string> list = source.Select((ExpectedDose dose) => GetEffectiveStatus(dose, stableLookup)).ToList();
		DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
		
		var now = DateTime.Now;
		DateOnly todayDate = DateOnly.FromDateTime(now);
		TimeOnly todayTime = TimeOnly.FromDateTime(now);
		var unmarkedList = new List<UnmarkedDoseResponse>();
		foreach (var dose in source)
		{
			var isPast = dose.ScheduledDate < todayDate || (dose.ScheduledDate == todayDate && dose.ScheduledTime < todayTime);
			if (isPast)
			{
				var key = new StableKey(dose.MedicationId, dose.ScheduledDate, dose.ScheduledTime);
				if (!stableLookup.ContainsKey(key))
				{
					var med = medications.FirstOrDefault(m => m.MedicationId == dose.MedicationId);
					unmarkedList.Add(new UnmarkedDoseResponse
					{
						MedicationId = dose.MedicationId,
						MedicationName = dose.DrugName,
						DosageStrength = med?.DosageStrength ?? string.Empty,
						ScheduledDate = dose.ScheduledDate,
						ScheduledTime = dose.ScheduledTime
					});
				}
			}
		}

		ComplianceReportResponse complianceReportResponse = new ComplianceReportResponse
		{
			PatientId = patientId,
			PeriodStartDate = startDate,
			PeriodEndDate = endDate,
			GeneratedAt = DateTime.UtcNow,
			TotalScheduledDoses = list.Count,
			TotalScheduledDosesToDate = source.Count((ExpectedDose d) => d.ScheduledDate <= today),
			TakenDoses = list.Count((string s) => s == "Taken"),
			DelayedDoses = list.Count((string s) => s == "Delayed"),
			SkippedDoses = list.Count((string s) => s == "Skipped"),
			MissedDoses = list.Count((string s) => s == "Missed"),
			OverallCompliancePercentage = CalculateCompliancePercentage(list),
			UnmarkedDoses = unmarkedList.OrderByDescending(ud => ud.ScheduledDate).ThenByDescending(ud => ud.ScheduledTime).ToList()
		};
		List<MedicationComplianceSummaryResponse> medicationSummaries = (from summary in (from dose in source
				group dose by new { dose.MedicationId, dose.DrugName }).Select(@group =>
			{
				List<string> list6 = @group.Select((ExpectedDose dose) => GetEffectiveStatus(dose, stableLookup)).ToList();
				return new MedicationComplianceSummaryResponse
				{
					MedicationId = @group.Key.MedicationId,
					DrugName = @group.Key.DrugName,
					TotalScheduledDoses = list6.Count,
					TakenDoses = list6.Count((string s) => s == "Taken"),
					SkippedDoses = list6.Count((string s) => s == "Skipped"),
					MissedDoses = list6.Count((string s) => s == "Missed"),
					DelayedDoses = list6.Count((string s) => s == "Delayed"),
					CompliancePercentage = CalculateCompliancePercentage(list6)
				};
			})
			orderby summary.DrugName
			select summary).ToList();
		complianceReportResponse.MedicationSummaries = medicationSummaries;
		List<DailyTrendResponse> list2 = new List<DailyTrendResponse>();
		Dictionary<DateOnly, List<ExpectedDose>> dictionary = (from d in source
			group d by d.ScheduledDate).ToDictionary((IGrouping<DateOnly, ExpectedDose> g) => g.Key, (IGrouping<DateOnly, ExpectedDose> g) => g.ToList());
		DateOnly dateOnly = startDate;
		while (dateOnly <= endDate)
		{
			List<ExpectedDose> valueOrDefault = dictionary.GetValueOrDefault(dateOnly, new List<ExpectedDose>());
			List<string> list3 = valueOrDefault.Select((ExpectedDose dose) => GetEffectiveStatus(dose, stableLookup)).ToList();
			list2.Add(new DailyTrendResponse
			{
				Date = dateOnly,
				TotalScheduled = list3.Count,
				TakenDoses = list3.Count((string s) => s == "Taken"),
				MissedDoses = list3.Count((string s) => s == "Missed"),
				CompliancePercentage = CalculateCompliancePercentage(list3)
			});
			dateOnly = dateOnly.AddDays(1);
		}
		complianceReportResponse.Trends = list2.OrderBy((DailyTrendResponse t) => t.Date).ToList();
		List<DailyComplianceDetail> list4 = new List<DailyComplianceDetail>();
		DateOnly dateOnly2 = startDate;
		while (dateOnly2 <= endDate)
		{
			DailyComplianceDetail dailyComplianceDetail = new DailyComplianceDetail
			{
				Date = dateOnly2
			};
			List<ExpectedDose> valueOrDefault2 = dictionary.GetValueOrDefault(dateOnly2, new List<ExpectedDose>());
			var enumerable = from d in valueOrDefault2
				group d by new { d.MedicationId, d.DrugName };
			foreach (var item in enumerable)
			{
				List<string> list5 = item.Select((ExpectedDose dose) => GetEffectiveStatus(dose, stableLookup)).ToList();
				dailyComplianceDetail.MedicationDetails.Add(new DailyMedicationSummary
				{
					DrugName = item.Key.DrugName,
					TotalScheduled = list5.Count,
					Taken = list5.Count((string s) => s == "Taken"),
					Missed = list5.Count((string s) => s == "Missed"),
					Delayed = list5.Count((string s) => s == "Delayed"),
					Skipped = list5.Count((string s) => s == "Skipped")
				});
			}
			list4.Add(dailyComplianceDetail);
			dateOnly2 = dateOnly2.AddDays(1);
		}
		complianceReportResponse.DailyDetails = list4;
		complianceReportResponse.Recommendations = GenerateRecommendations(complianceReportResponse.OverallCompliancePercentage, complianceReportResponse.MedicationSummaries);
		return complianceReportResponse;
	}

	private static List<ExpectedDose> BuildExpectedDoses(IReadOnlyList<Medication> medications, DateOnly fromDate, DateOnly toDate)
	{
		List<ExpectedDose> list = new List<ExpectedDose>();
		foreach (Medication medication in medications)
		{
			DateOnly dateOnly = ((medication.StartDate > fromDate) ? medication.StartDate : fromDate);
			DateOnly dateOnly2 = ((medication.EndDate.HasValue && medication.EndDate.Value < toDate) ? medication.EndDate.Value : toDate);
			if (dateOnly2 < dateOnly)
			{
				continue;
			}
			foreach (DoseSchedule item in medication.DoseSchedules.Where((DoseSchedule schedule) => schedule.IsActive))
			{
				DateOnly dateOnly3 = dateOnly;
				while (dateOnly3 <= dateOnly2)
				{
					if (!item.DayOfWeek.HasValue || item.DayOfWeek.Value == (int)dateOnly3.DayOfWeek)
					{
						list.Add(new ExpectedDose(medication.MedicationId, medication.DrugName, item.DoseScheduleId, dateOnly3, item.ScheduledTime));
					}
					dateOnly3 = dateOnly3.AddDays(1);
				}
			}
		}
		return list;
	}

	private static string GetEffectiveStatus(ExpectedDose dose, Dictionary<StableKey, IntakeLog> stableLookup)
	{
		var key = new StableKey(dose.MedicationId, dose.ScheduledDate, dose.ScheduledTime);
		if (stableLookup.TryGetValue(key, out IntakeLog? log))
		{
			string? text = IntakeStatuses.All.FirstOrDefault((string validStatus) => string.Equals(validStatus, log.Status?.Trim(), StringComparison.OrdinalIgnoreCase));
			return text ?? log.Status?.Trim() ?? string.Empty;
		}

		// No log found: if the dose was due on or before today, it counts as Missed.
		// Future doses (not yet due) remain empty — they haven't occurred yet.
		DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
		return dose.ScheduledDate <= today ? "Missed" : string.Empty;
	}

	private static decimal CalculateCompliancePercentage(IReadOnlyList<string> statuses)
	{
		// Only count doses that have actually occurred (non-empty status = past doses)
		var pastStatuses = statuses.Where(s => !string.IsNullOrEmpty(s)).ToList();
		if (pastStatuses.Count == 0)
		{
			return 0m;
		}
		decimal num = pastStatuses.Sum(delegate(string status)
		{
			if (status == "Taken")
			{
				return 2.0m;
			}
			return (status == "Delayed") ? 1.0m : 0m;
		});
		return Math.Round(num / ((decimal)pastStatuses.Count * 2.0m) * 100m, 2);
	}

	private string GenerateRecommendations(decimal overallCompliance, List<MedicationComplianceSummaryResponse> medicationSummaries)
	{
		List<string> list = new List<string>();
		if (overallCompliance >= 90m)
		{
			list.Add("Excellent adherence. Keep up the good work!");
		}
		else if (overallCompliance >= 75m)
		{
			list.Add("Good adherence, but there is room for improvement. Try using alarms to minimize missed doses.");
		}
		else
		{
			list.Add("Compliance is below target. Please review your medication schedule and consider discussing potential barriers with your doctor or pharmacist.");
		}
		MedicationComplianceSummaryResponse medicationComplianceSummaryResponse = medicationSummaries.OrderBy((MedicationComplianceSummaryResponse m) => m.CompliancePercentage).FirstOrDefault();
		if (medicationComplianceSummaryResponse != null && medicationComplianceSummaryResponse.CompliancePercentage < 75m)
		{
			list.Add($"Noticeable difficulty with {medicationComplianceSummaryResponse.DrugName} ({medicationComplianceSummaryResponse.CompliancePercentage}%). If side effects or scheduling are an issue, consult your healthcare provider.");
		}
		return string.Join(" ", list);
	}
}

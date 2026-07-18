using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MediAlert.DTOs.Compliance;
using MediAlert.Models;
using MediAlert.Services.Reports.Interfaces;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MediAlert.Services.Reports;

public sealed class ComplianceReportPdfExportService : IPdfExportService
{
	public Task<byte[]> GenerateComplianceReportPdfAsync(ComplianceReportResponse reportData, Patient patient)
	{
		Document document = Document.Create(delegate(IDocumentContainer container)
		{
			container.Page(delegate(PageDescriptor page)
			{
				page.Size(PageSizes.A4);
				page.Margin(2f, Unit.Centimetre);
				page.PageColor(Colors.White);
				page.DefaultTextStyle((TextStyle x) => x.FontSize(11f).FontFamily("Arial"));
				page.Header().Element(delegate(IContainer x)
				{
					ComposeHeader(x, patient, reportData);
				}, "x => ComposeHeader(x, patient, reportData)", "GenerateComplianceReportPdfAsync", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 24);
				page.Content().Element(delegate(IContainer x)
				{
					ComposeContent(x, reportData);
				}, "x => ComposeContent(x, reportData)", "GenerateComplianceReportPdfAsync", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 25);
				page.Footer().Element((Action<IContainer>)ComposeFooter, "ComposeFooter", "GenerateComplianceReportPdfAsync", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 26);
			});
		});
		return Task.FromResult(document.GeneratePdf());
	}

	private void ComposeHeader(IContainer container, Patient patient, ComplianceReportResponse reportData)
	{
		container.Row(delegate(RowDescriptor row)
		{
			row.RelativeItem().Column(delegate(ColumnDescriptor column)
			{
				column.Item().Text("MediAlert").FontSize(24f)
					.SemiBold()
					.FontColor(Colors.Blue.Darken2);
				column.Item().Text("Medication Report").FontSize(16f)
					.FontColor(Colors.Grey.Darken1);
				column.Item().PaddingTop(10f).Text(delegate(TextDescriptor text)
				{
					text.Span("Patient: ").SemiBold();
					text.Span(patient.User?.FullName ?? "Unknown");
				});
				column.Item().Text(delegate(TextDescriptor text)
				{
					text.Span("Period: ").SemiBold();
					text.Span($"{reportData.PeriodStartDate:MMM dd, yyyy} - {reportData.PeriodEndDate:MMM dd, yyyy}");
				});
			});
			row.ConstantItem(100f).Height(50f).Placeholder();
		});
	}

	private void ComposeContent(IContainer container, ComplianceReportResponse reportData)
	{
		container.PaddingVertical(1f, Unit.Centimetre).Column(delegate(ColumnDescriptor column)
		{
			column.Spacing(20f);
			column.Item().Element(delegate(IContainer x)
			{
				ComposeSummarySection(x, reportData);
			}, "x => ComposeSummarySection(x, reportData)", "ComposeContent", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 65);
			column.Item().Element(delegate(IContainer x)
			{
				ComposeMedicationTable(x, reportData);
			}, "x => ComposeMedicationTable(x, reportData)", "ComposeContent", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 68);
			column.Item().Element(delegate(IContainer x)
			{
				ComposeUnmarkedDosesSection(x, reportData);
			}, "x => ComposeUnmarkedDosesSection(x, reportData)", "ComposeContent", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 70);
			column.Item().Element(delegate(IContainer x)
			{
				ComposeTrendsChart(x, reportData);
			}, "x => ComposeTrendsChart(x, reportData)", "ComposeContent", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 71);
			column.Item().Element(delegate(IContainer x)
			{
				ComposeDailyDetailsTable(x, reportData);
			}, "x => ComposeDailyDetailsTable(x, reportData)", "ComposeContent", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 74);
			column.Item().Element(delegate(IContainer x)
			{
				ComposeRecommendations(x, reportData);
			}, "x => ComposeRecommendations(x, reportData)", "ComposeContent", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 77);
			if (reportData.SavedInteractionReports != null && reportData.SavedInteractionReports.Any())
			{
				column.Item().Element(delegate(IContainer x)
				{
					ComposeSavedInteractionReports(x, reportData.SavedInteractionReports);
				}, "x => ComposeSavedInteractionReports(x, reportData.SavedInteractionReports)", "ComposeContent", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 82);
			}
		});
	}

	private void ComposeSummarySection(IContainer container, ComplianceReportResponse reportData)
	{
		container.Background(Colors.Grey.Lighten4).Padding(10f).Column(delegate(ColumnDescriptor column)
		{
			column.Spacing(5f);
			column.Item().Text("Overall Summary").FontSize(14f)
				.SemiBold();
			column.Item().Row(delegate(RowDescriptor row)
			{
				row.RelativeItem().Text($"Medication Consistency: {reportData.OverallCompliancePercentage}%").FontSize(12f)
					.SemiBold()
					.FontColor((reportData.OverallCompliancePercentage >= 80m) ? Colors.Green.Medium : Colors.Red.Medium);
				row.RelativeItem().Text($"Scheduled Doses: {reportData.TotalScheduledDoses}");
				row.RelativeItem().Text($"Taken: {reportData.TakenDoses}");
			});
			column.Item().Row(delegate(RowDescriptor row)
			{
				row.RelativeItem().Text($"Missed: {reportData.MissedDoses}").FontColor(Colors.Red.Medium);
				row.RelativeItem().Text($"Skipped: {reportData.SkippedDoses}").FontColor(Colors.Orange.Medium);
				row.RelativeItem().Text($"Delayed: {reportData.DelayedDoses}").FontColor(Colors.Blue.Medium);
			});
			column.Item().Row(delegate(RowDescriptor row)
			{
				row.RelativeItem().Text($"Scheduled To Date: {reportData.TotalScheduledDosesToDate}");
				row.RelativeItem().Text("");
				row.RelativeItem().Text("");
			});
		});
	}

	private void ComposeMedicationTable(IContainer container, ComplianceReportResponse reportData)
	{
		container.Column(delegate(ColumnDescriptor column)
		{
			column.Item().PaddingBottom(5f).Text("Medication Breakdown")
				.FontSize(14f)
				.SemiBold();
			column.Item().Table(delegate(TableDescriptor table)
			{
				table.ColumnsDefinition(delegate(TableColumnsDefinitionDescriptor columns)
				{
					columns.RelativeColumn(3f);
					columns.RelativeColumn();
					columns.RelativeColumn();
					columns.RelativeColumn();
					columns.RelativeColumn();
				});
				table.Header(delegate(TableCellDescriptor header)
				{
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeMedicationTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 131).Text("Drug Name");
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeMedicationTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 132).AlignRight().Text("Scheduled");
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeMedicationTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 133).AlignRight().Text("Taken");
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeMedicationTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 134).AlignRight().Text("Missed");
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeMedicationTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 135).AlignRight().Text("Consistency");
				});
				foreach (MedicationComplianceSummaryResponse medicationSummary in reportData.MedicationSummaries)
				{
					((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeMedicationTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 145).Text(medicationSummary.DrugName);
					((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeMedicationTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 146).AlignRight().Text(medicationSummary.TotalScheduledDoses.ToString());
					((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeMedicationTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 147).AlignRight().Text(medicationSummary.TakenDoses.ToString());
					((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeMedicationTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 148).AlignRight().Text(medicationSummary.MissedDoses.ToString());
					((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeMedicationTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 149).AlignRight().Text($"{medicationSummary.CompliancePercentage}%")
						.FontColor((medicationSummary.CompliancePercentage >= 80m) ? Colors.Green.Medium : Colors.Red.Medium);
				}
			});
		});
		static IContainer CellStyle(IContainer element)
		{
			return element.DefaultTextStyle((TextStyle x) => x.SemiBold()).PaddingVertical(5f).BorderBottom(1f)
				.BorderColor(Colors.Black);
		}
		static IContainer CellStyle2(IContainer element)
		{
			return element.BorderBottom(1f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5f);
		}
	}

	private void ComposeUnmarkedDosesSection(IContainer container, ComplianceReportResponse reportData)
	{
		container.Column(delegate(ColumnDescriptor column)
		{
			column.Spacing(5f);
			column.Item().PaddingBottom(5f).Text($"Unmarked / Pending Doses ({reportData.UnmarkedDoses.Count})")
				.FontSize(14f)
				.SemiBold();

			if (reportData.UnmarkedDoses.Count == 0)
			{
				column.Item().Background(Colors.Green.Lighten5).Padding(10f).Text("Great job! All scheduled doses up to this date have been logged.").FontColor(Colors.Green.Darken2).SemiBold();
			}
			else
			{
				column.Item().Table(delegate(TableDescriptor table)
				{
					table.ColumnsDefinition(delegate(TableColumnsDefinitionDescriptor columns)
					{
						columns.RelativeColumn(3f);
						columns.RelativeColumn();
						columns.RelativeColumn(2f);
						columns.RelativeColumn();
					});
					table.Header(delegate(TableCellDescriptor header)
					{
						((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeUnmarkedDosesSection", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 0).Text("Medication");
						((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeUnmarkedDosesSection", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 0).Text("Strength");
						((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeUnmarkedDosesSection", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 0).Text("Scheduled Date & Time");
						((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeUnmarkedDosesSection", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 0).AlignRight().Text("Status");
					});
					foreach (var dose in reportData.UnmarkedDoses)
					{
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeUnmarkedDosesSection", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 0).Text(dose.MedicationName);
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeUnmarkedDosesSection", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 0).Text(dose.DosageStrength);
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeUnmarkedDosesSection", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 0).Text($"{dose.ScheduledDate:MMM dd, yyyy} at {dose.ScheduledTime:h:mm tt}");
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeUnmarkedDosesSection", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 0).AlignRight().Text("UNMARKED").FontColor(Colors.Grey.Medium);
					}
				});
			}
		});

		static IContainer CellStyle(IContainer element)
		{
			return element.DefaultTextStyle((TextStyle x) => x.SemiBold()).PaddingVertical(5f).BorderBottom(1f)
				.BorderColor(Colors.Black);
		}
		static IContainer CellStyle2(IContainer element)
		{
			return element.BorderBottom(1f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3f)
				.DefaultTextStyle((TextStyle x) => x.FontSize(9f));
		}
	}

	private void ComposeTrendsChart(IContainer container, ComplianceReportResponse reportData)
	{
		if (reportData.Trends == null || !reportData.Trends.Any())
		{
			return;
		}
		container.Column(delegate(ColumnDescriptor column)
		{
			column.Item().PaddingBottom(5f).Text("Daily Consistency Trend (Visualized)")
				.FontSize(14f)
				.SemiBold();
			column.Item().Table(delegate(TableDescriptor table)
			{
				table.ColumnsDefinition(delegate(TableColumnsDefinitionDescriptor columns)
				{
					columns.ConstantColumn(80f);
					columns.RelativeColumn();
					columns.ConstantColumn(50f);
				});
				foreach (DailyTrendResponse trend in reportData.Trends)
				{
					table.Cell().PaddingVertical(2f).Text(trend.Date.ToString("MMM dd"))
						.FontSize(10f);
					table.Cell().PaddingVertical(2f).AlignMiddle()
						.Row(delegate(RowDescriptor row)
						{
							float num = (float)trend.CompliancePercentage / 100f;
							Color color = ((trend.CompliancePercentage >= 80m) ? Colors.Green.Medium : ((trend.CompliancePercentage >= 50m) ? Colors.Orange.Medium : Colors.Red.Medium));
							if (num > 0f)
							{
								row.RelativeItem(num).Height(10f).Background(color);
							}
							if (num < 1f)
							{
								row.RelativeItem(1f - num).Height(10f).Background(Colors.Grey.Lighten3);
							}
						});
					table.Cell().PaddingVertical(2f).AlignRight()
						.Text($"{trend.CompliancePercentage}%")
						.FontSize(10f);
				}
			});
		});
	}

	private void ComposeRecommendations(IContainer container, ComplianceReportResponse reportData)
	{
		if (!string.IsNullOrWhiteSpace(reportData.Recommendations))
		{
			container.Background(Colors.Blue.Lighten5).Padding(10f).Column(delegate(ColumnDescriptor column)
			{
				column.Item().Text("Recommendations").FontSize(14f)
					.SemiBold()
					.FontColor(Colors.Blue.Darken2);
				column.Item().PaddingTop(5f).Text(reportData.Recommendations);
			});
		}
	}

	private void ComposeDailyDetailsTable(IContainer container, ComplianceReportResponse reportData)
	{
		if (reportData.DailyDetails == null || !reportData.DailyDetails.Any())
		{
			return;
		}
		container.Column(delegate(ColumnDescriptor column)
		{
			column.Item().PaddingBottom(5f).Text("Daily Intake Breakdown")
				.FontSize(14f)
				.SemiBold();
			column.Item().Table(delegate(TableDescriptor table)
			{
				table.ColumnsDefinition(delegate(TableColumnsDefinitionDescriptor columns)
				{
					columns.ConstantColumn(80f);
					columns.RelativeColumn(3f);
					columns.RelativeColumn();
					columns.RelativeColumn();
					columns.RelativeColumn();
					columns.RelativeColumn();
					columns.RelativeColumn();
				});
				table.Header(delegate(TableCellDescriptor header)
				{
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 244).Text("Date");
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 245).Text("Medication");
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 246).AlignRight().Text("Sch.");
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 247).AlignRight().Text("Tkn.");
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 248).AlignRight().Text("Msd.");
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 249).AlignRight().Text("Dly.");
					((IContainer)header.Cell()).Element((Func<IContainer, IContainer>)CellStyle, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 250).AlignRight().Text("Skp.");
				});
				foreach (DailyComplianceDetail dailyDetail in reportData.DailyDetails)
				{
					bool flag = true;
					foreach (DailyMedicationSummary medicationDetail in dailyDetail.MedicationDetails)
					{
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 263).Text(flag ? dailyDetail.Date.ToString("yyyy-MM-dd") : "");
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 264).Text(medicationDetail.DrugName);
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 265).AlignRight().Text(medicationDetail.TotalScheduled.ToString());
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 266).AlignRight().Text(medicationDetail.Taken.ToString());
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 267).AlignRight().Text(medicationDetail.Missed.ToString());
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 268).AlignRight().Text(medicationDetail.Delayed.ToString());
						((IContainer)table.Cell()).Element((Func<IContainer, IContainer>)CellStyle2, "CellStyle", "ComposeDailyDetailsTable", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 269).AlignRight().Text(medicationDetail.Skipped.ToString());
						flag = false;
					}
				}
			});
		});
		static IContainer CellStyle(IContainer element)
		{
			return element.DefaultTextStyle((TextStyle x) => x.SemiBold()).PaddingVertical(5f).BorderBottom(1f)
				.BorderColor(Colors.Black);
		}
		static IContainer CellStyle2(IContainer element)
		{
			return element.BorderBottom(1f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3f)
				.DefaultTextStyle((TextStyle x) => x.FontSize(9f));
		}
	}

	private void ComposeFooter(IContainer container)
	{
		container.AlignCenter().Text(delegate(TextDescriptor x)
		{
			x.Span("Page ");
			x.CurrentPageNumber();
			x.Span(" of ");
			x.TotalPages();
		});
	}

	private void ComposeSavedInteractionReports(IContainer container, List<SavedInteractionReportResponse> interactionReports)
	{
		container.Column(delegate(ColumnDescriptor column)
		{
			column.Item().PaddingBottom(5f).Text("Saved Drug Interaction Reports")
				.FontSize(14f)
				.SemiBold();
			foreach (SavedInteractionReportResponse report in interactionReports)
			{
				column.Item().PaddingBottom(10f).Border(1f)
					.BorderColor(Colors.Grey.Lighten2)
					.Background(Colors.Grey.Lighten5)
					.Padding(10f)
					.Column(delegate(ColumnDescriptor innerColumn)
					{
						innerColumn.Spacing(5f);
						innerColumn.Item().Row(delegate(RowDescriptor row)
						{
							row.RelativeItem().Text(delegate(TextDescriptor text)
							{
								text.Span("Query Drug: ").SemiBold();
								text.Span(report.QueryDrugName);
							});
							row.RelativeItem().Text(delegate(TextDescriptor text)
							{
								text.Span("Severity: ").SemiBold();
								Color medium;
								switch (report.SeverityLevel.ToLower())
								{
								case "high":
								case "major":
								case "contraindicated":
									medium = Colors.Red.Medium;
									break;
								case "moderate":
									medium = Colors.Orange.Medium;
									break;
								case "low":
								case "minor":
									medium = Colors.Blue.Medium;
									break;
								default:
									medium = Colors.Green.Medium;
									break;
								}
								Color color = medium;
								text.Span(report.SeverityLevel).FontColor(color);
							});
						});
						innerColumn.Item().Text(delegate(TextDescriptor text)
						{
							text.Span("Compared Against: ").SemiBold();
							text.Span(report.ExistingDrugNames);
						});
						innerColumn.Item().Text(delegate(TextDescriptor text)
						{
							text.Span("Details: ").SemiBold();
							text.Span(report.ExplanationText);
						});
						innerColumn.Item().AlignRight().Text($"Generated: {report.GeneratedAt.ToLocalTime():yyyy-MM-dd HH:mm}")
							.FontSize(8f)
							.FontColor(Colors.Grey.Darken1);
					});
			}
		});
	}

	public Task<byte[]> GenerateInteractionReportPdfAsync(InteractionReport report, Patient patient)
	{
		Document document = Document.Create(delegate(IDocumentContainer container)
		{
			container.Page(delegate(PageDescriptor page)
			{
				page.Size(PageSizes.A4);
				page.Margin(2f, Unit.Centimetre);
				page.PageColor(Colors.White);
				page.DefaultTextStyle((TextStyle x) => x.FontSize(11f).FontFamily("Arial"));
				page.Header().Element(delegate(IContainer x)
				{
					ComposeInteractionHeader(x, patient, report);
				}, "x => ComposeInteractionHeader(x, patient, report)", "GenerateInteractionReportPdfAsync", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 355);
				page.Content().Element(delegate(IContainer x)
				{
					ComposeInteractionContent(x, report);
				}, "x => ComposeInteractionContent(x, report)", "GenerateInteractionReportPdfAsync", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 356);
				page.Footer().Element((Action<IContainer>)ComposeFooter, "ComposeFooter", "GenerateInteractionReportPdfAsync", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 357);
			});
		});
		return Task.FromResult(document.GeneratePdf());
	}

	private void ComposeInteractionHeader(IContainer container, Patient patient, InteractionReport report)
	{
		container.Row(delegate(RowDescriptor row)
		{
			row.RelativeItem().Column(delegate(ColumnDescriptor column)
			{
				column.Item().Text("MediAlert").FontSize(24f)
					.SemiBold()
					.FontColor(Colors.Blue.Darken2);
				column.Item().Text("Drug Interaction Report").FontSize(16f)
					.FontColor(Colors.Grey.Darken1);
				column.Item().PaddingTop(10f).Text(delegate(TextDescriptor text)
				{
					text.Span("Patient: ").SemiBold();
					text.Span(patient.User?.FullName ?? "Unknown");
				});
				column.Item().Text(delegate(TextDescriptor text)
				{
					text.Span("Date: ").SemiBold();
					text.Span($"{report.GeneratedAt.ToLocalTime():MMM dd, yyyy HH:mm}");
				});
			});
			row.ConstantItem(100f).Height(50f).Placeholder();
		});
	}

	private void ComposeInteractionContent(IContainer container, InteractionReport report)
	{
		container.PaddingVertical(1f, Unit.Centimetre).Column(delegate(ColumnDescriptor column)
		{
			column.Spacing(15f);
			column.Item().Text("Interaction Details").FontSize(14f)
				.SemiBold();
			column.Item().Border(1f).BorderColor(Colors.Grey.Lighten2)
				.Background(Colors.Grey.Lighten5)
				.Padding(15f)
				.Column(delegate(ColumnDescriptor innerColumn)
				{
					innerColumn.Spacing(10f);
					innerColumn.Item().Row(delegate(RowDescriptor row)
					{
						row.RelativeItem().Text(delegate(TextDescriptor text)
						{
							text.Span("Query Drug: ").SemiBold();
							text.Span(report.QueryDrugName);
						});
						row.RelativeItem().Text(delegate(TextDescriptor text)
						{
							text.Span("Severity Level: ").SemiBold();
							Color medium;
							switch (report.SeverityLevel.ToLower())
							{
							case "high":
							case "major":
							case "contraindicated":
								medium = Colors.Red.Medium;
								break;
							case "moderate":
								medium = Colors.Orange.Medium;
								break;
							case "low":
							case "minor":
								medium = Colors.Blue.Medium;
								break;
							default:
								medium = Colors.Green.Medium;
								break;
							}
							Color color = medium;
							text.Span(report.SeverityLevel).FontColor(color);
						});
					});
					innerColumn.Item().Text(delegate(TextDescriptor text)
					{
						text.Span("Compared Against: ").SemiBold();
						text.Span(report.ExistingDrugNames);
					});
					innerColumn.Item().LineHorizontal(1f).LineColor(Colors.Grey.Lighten2);
					innerColumn.Item().Text(delegate(TextDescriptor text)
					{
						text.Span("Explanation:").SemiBold().Underline();
					});
					innerColumn.Item().Text(report.ExplanationText);
				});
		});
	}

	public Task<byte[]> GenerateAllInteractionReportsPdfAsync(List<InteractionReport> reports, Patient patient)
	{
		Document document = Document.Create(delegate(IDocumentContainer container)
		{
			container.Page(delegate(PageDescriptor page)
			{
				page.Size(PageSizes.A4);
				page.Margin(2f, Unit.Centimetre);
				page.PageColor(Colors.White);
				page.DefaultTextStyle((TextStyle x) => x.FontSize(11f).FontFamily("Arial"));
				page.Header().Element(delegate(IContainer x)
				{
					ComposeAllInteractionsHeader(x, patient);
				}, "x => ComposeAllInteractionsHeader(x, patient)", "GenerateAllInteractionReportsPdfAsync", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 452);
				page.Content().Element(delegate(IContainer x)
				{
					ComposeAllInteractionsContent(x, reports);
				}, "x => ComposeAllInteractionsContent(x, reports)", "GenerateAllInteractionReportsPdfAsync", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 453);
				page.Footer().Element((Action<IContainer>)ComposeFooter, "ComposeFooter", "GenerateAllInteractionReportsPdfAsync", "C:\\Users\\STS\\Desktop\\MediAlert\\Services\\Reports\\ComplianceReportPdfExportService.cs", 454);
			});
		});
		return Task.FromResult(document.GeneratePdf());
	}

	private void ComposeAllInteractionsHeader(IContainer container, Patient patient)
	{
		container.Row(delegate(RowDescriptor row)
		{
			row.RelativeItem().Column(delegate(ColumnDescriptor column)
			{
				column.Item().Text("MediAlert").FontSize(24f)
					.SemiBold()
					.FontColor(Colors.Blue.Darken2);
				column.Item().Text("All Saved Drug Interaction Reports").FontSize(16f)
					.FontColor(Colors.Grey.Darken1);
				column.Item().PaddingTop(10f).Text(delegate(TextDescriptor text)
				{
					text.Span("Patient: ").SemiBold();
					text.Span(patient.User?.FullName ?? "Unknown");
				});
				column.Item().Text(delegate(TextDescriptor text)
				{
					text.Span("Generated: ").SemiBold();
					text.Span($"{DateTime.Now:MMM dd, yyyy HH:mm}");
				});
			});
			row.ConstantItem(100f).Height(50f).Placeholder();
		});
	}

	private void ComposeAllInteractionsContent(IContainer container, List<InteractionReport> reports)
	{
		container.PaddingVertical(1f, Unit.Centimetre).Column(delegate(ColumnDescriptor column)
		{
			column.Spacing(20f);
			column.Item().Text("Saved Drug Interaction Reports Summary").FontSize(14f)
				.SemiBold();
			if (reports == null || !reports.Any())
			{
				column.Item().Text("No saved interaction reports found.").Italic();
				return;
			}
			foreach (InteractionReport report in reports)
			{
				column.Item().PaddingBottom(10f).Border(1f)
					.BorderColor(Colors.Grey.Lighten2)
					.Background(Colors.Grey.Lighten5)
					.Padding(15f)
					.Column(delegate(ColumnDescriptor innerColumn)
					{
						innerColumn.Spacing(10f);
						innerColumn.Item().Row(delegate(RowDescriptor row)
						{
							row.RelativeItem().Text(delegate(TextDescriptor text)
							{
								text.Span("Query Drug: ").SemiBold();
								text.Span(report.QueryDrugName);
							});
							row.RelativeItem().Text(delegate(TextDescriptor text)
							{
								text.Span("Severity Level: ").SemiBold();
								Color medium;
								switch (report.SeverityLevel.ToLower())
								{
								case "high":
								case "major":
								case "contraindicated":
									medium = Colors.Red.Medium;
									break;
								case "moderate":
									medium = Colors.Orange.Medium;
									break;
								case "low":
								case "minor":
									medium = Colors.Blue.Medium;
									break;
								default:
									medium = Colors.Green.Medium;
									break;
								}
								Color color = medium;
								text.Span(report.SeverityLevel).FontColor(color);
							});
						});
						innerColumn.Item().Text(delegate(TextDescriptor text)
						{
							text.Span("Compared Against: ").SemiBold();
							text.Span(report.ExistingDrugNames);
						});
						innerColumn.Item().LineHorizontal(1f).LineColor(Colors.Grey.Lighten2);
						innerColumn.Item().Text(delegate(TextDescriptor text)
						{
							text.Span("Explanation:").SemiBold().Underline();
						});
						innerColumn.Item().Text(report.ExplanationText);
						innerColumn.Item().AlignRight().Text($"Generated: {report.GeneratedAt.ToLocalTime():yyyy-MM-dd HH:mm}")
							.FontSize(8f)
							.FontColor(Colors.Grey.Darken1);
					});
			}
		});
	}
}

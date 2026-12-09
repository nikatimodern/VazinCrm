using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CRM.Core.Domain.Sms.Enums;
using CRM.EndPoint.FrontEnd.IServices.Sms;
using CRM.EndPoint.FrontEnd.Models.Configuration;
using CRM.EndPoint.FrontEnd.Models.Sms;
using CRM.EndPoint.FrontEnd.Services.Cartables;
using IPE.SmsIrClient;
using IPE.SmsIrClient.Models.Requests;
using Microsoft.Extensions.Configuration;

namespace CRM.EndPoint.FrontEnd.Services.Sms;

public sealed class SmsIrService : ISmsIrService {
    private readonly SmsIr _smsIr;
    private readonly SmsSetting _smsConfig;

    public SmsIrService(IConfiguration configuration)
    {
        _smsConfig = configuration?.GetSection("SmsIrConfig").Get<SmsSetting>();
        var apiKey = _smsConfig.ApiKey ?? throw new InvalidOperationException("SmsIr API Key is not configured.");

        _smsIr = new SmsIr(apiKey);
    }

    public async Task<SmsDashboardModel> GetDashboardAsync()
    {
        var credit = await _smsIr.GetCreditAsync();
        var lines = await _smsIr.GetLinesAsync();

        return new SmsDashboardModel {
            Provider = "SMS.ir",
            Credit = credit.Status == 1 ? credit.Data : null,
            Lines = lines.Status == 1 ? lines.Data.Select(l => l.ToString()).ToList() : []
        };
    }

    public async Task<SmsReportResult> GetReportsAsync(int page = 1, int pageSize = 100)
    {
        var result = await _smsIr.GetLiveReportAsync(page, pageSize);

        if (result.Status != 1 || result.Data == null)
            return new SmsReportResult();

        var items = result.Data.Select(x => new SmsReportModel {
            MessageId = x.MessageId,
            Mobile = x.Mobile.ToString(),
            DeliveryState = x.DeliveryState.ToString(),
            DeliveryStateTxt = GetDeliveryStateText(x.DeliveryState),
            SendDateTime = DateTimeOffset.FromUnixTimeSeconds(x.SendDateTime).DateTime,
            DeliveryDateTime = DateTimeOffset.FromUnixTimeSeconds(x.DeliveryDateTime.Value).DateTime,
            MessageText = x.MessageText
        }).ToList();


        return new SmsReportResult {
            Data = items,
        };
    }

    private static string GetDeliveryStateText(byte? state)
    {
        return state switch {
            1 => "تحویل شده",
            2 => "تحویل نشده",
            3 => "در انتظار",
            _ => "نامشخص"
        };
    }

    public async Task<SmsReceiveResult> GetReceivesAsync(int page = 1, int pageSize = 100, bool sortByNewest = true)
    {
        var result = await _smsIr.GetLiveReceivesAsync(page, pageSize, sortByNewest);

        if (result?.Status != 1 || result.Data == null)
            return new SmsReceiveResult();

        var items = result.Data
            .Select(x => new SmsReceiveModel {
                MessageId = x.ReceiveReturnId,
                Mobile = x.Mobile.ToString(),
                MessageText = x.MessageText,
                Number = x.Number.ToString(),
                ReceivedDateTime = DateTimeOffset.FromUnixTimeSeconds(x.ReceivedDateTime).DateTime
            })
            .ToList();

        return new SmsReceiveResult {
            Data = items,
        };
    }

    public async Task<ResponseSmsModel> SendTextAsync(string[] mobiles, string messageText, int? sendDateTime = null)
    {
        var lineNumber = long.Parse(_smsConfig.LineNumber);
        var result = await _smsIr.BulkSendAsync(lineNumber, messageText, mobiles, sendDateTime);

        return new ResponseSmsModel {
            Code = result.Status == 1 ? 200 : result.Status,
            Message = result.Message
        };
    }


    public async Task<ResponseSmsModel> SendPatternAsync(SmsJob job)
    {
        var res = new ResponseSmsModel();

        try
        {
            string patternCode;
            List<VerifySendParameter> parameters;

            switch (job.PatternType)
            {
                // تایید پیش‌فاکتور توسط مشتری
                case SmsPatternType.AcceptPfactorToCustomer:
                    patternCode = _smsConfig.Patterns.AcceptPfactorToCustomer;

                    parameters = [
                        new VerifySendParameter("number", job.SerialNumber),
                        new VerifySendParameter("link", job.PfactorId?.ToString().Substring(0, 7))
                    ];
                    break;

                case SmsPatternType.ReacceptEditedPfactorToCustomer:
                    patternCode = _smsConfig.Patterns.ReacceptEditedPfactorToCustomer;

                    parameters = [
                        new VerifySendParameter("number", job.SerialNumber),
                        new VerifySendParameter("link", job.PfactorId?.ToString().Substring(0, 7))
                    ];
                    break;

                // تایید پیش‌فاکتور توسط تامین
                case SmsPatternType.AcceptPfactorToTamin:
                    patternCode = _smsConfig.Patterns.AcceptPfactorToTamin;

                    parameters = [
                        new VerifySendParameter("number", job.SerialNumber),
                        new VerifySendParameter("link", CartableLinks.PreFactorsQuery)
                    ];
                    break;

                // تایید مدیر فروش برای مشتری
                case SmsPatternType.AcceptedSalesAdminToCustomer:
                    patternCode = _smsConfig.Patterns.AcceptedSalesAdminToCustomer;

                    parameters = [new VerifySendParameter("number", job.SerialNumber)];
                    break;

                // محصول آماده تحویل
                case SmsPatternType.ReadyToDeliverToCustomer:
                    patternCode = _smsConfig.Patterns.ReadyToDeliverToCustomer;

                    parameters = [new VerifySendParameter("number", job.SerialNumber)];
                    break;

                // لینک واریز پیش‌پرداخت
                case SmsPatternType.PaymentLinkToCustomer:
                    patternCode = _smsConfig.Patterns.PaymentPfactorLink;

                    parameters = [
                        new VerifySendParameter("number", job.SerialNumber!),
                        new VerifySendParameter("link", job.PfactorId?.ToString().Substring(0, 7))
                    ];
                    break;

                // OTP Login
                case SmsPatternType.OtpLogin:
                    patternCode = _smsConfig.Patterns.OtpLogin;

                    parameters = [new VerifySendParameter("number", job.Code)];
                    break;

                // OTP Forgot Password
                case SmsPatternType.OtpForgot:
                    patternCode = _smsConfig.Patterns.OtpForgot;

                    parameters = [new VerifySendParameter("number", job.Code)];
                    break;


                // chat reminder
                case SmsPatternType.ChatReminder:
                    patternCode = _smsConfig.Patterns.ChatReminder;

                    parameters = [new VerifySendParameter("number", job.Mobile)];
                    break;


                default:
                    throw new NotSupportedException($"SMS type '{job.PatternType}' is not supported by SMS.ir.");
            }

            var templateId = int.Parse(patternCode);

            var result = await _smsIr.VerifySendAsync(job.Mobile, templateId, parameters.ToArray());

            res.Code = result.Status == 1 ? 200 : result.Status;
            res.Message = result.Message;

            return res;
        }
        catch (Exception ex)
        {
            res.Code = 0;
            res.Message = ex.Message;

            return res;
        }
    }
}

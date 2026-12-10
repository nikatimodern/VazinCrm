using System;
using CRM.Core.Domain.AccessCatalog.Repositories;
using System.Threading;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CRM.Core.Domain.Accountancies.Entities;
using CRM.Core.Domain.Accountancies.Enum;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Carizos.Entities;
using CRM.Core.Domain.Carizos.Enum;
using CRM.Core.Domain.PreFactors.Entities;
using CRM.Infrastructures.Sql;
using Generics.Infrastructures.Sql;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CRM.EndPoint.FrontEnd.Services.Carizo {
    public class TaskServices {
        private readonly UserManager<AppUser> userManager;
        private readonly DateTimeServices dts;
        private readonly CRMContextDb db;
        private readonly UserContextDb udb;
        private readonly IDocumentAccess access;

        public TaskServices(UserManager<AppUser> userManager, DateTimeServices dts, CRMContextDb db, UserContextDb udb, IDocumentAccess access)
        {
            this.userManager = userManager;
            this.dts = dts;
            this.db = db;
            this.udb = udb;
            this.access = access;
        }

        public async Task CreatePreFactorAccountancyTasks(Accountancy acc, CancellationToken ct)
        {
            if (acc.InvoiceType != InvoiceTypeEnum.پیش_فاکتور) return;

            var isUpdatedAcc = await RemoveAccountancyTasks(acc.Id);

            var financialExperts = await userManager.GetUsersInRoleAsync("کارشناس مالی");
            var taskCreator = await GetTaskCreator();

            var pf = await db.PreFactors.AsNoTracking().FirstOrDefaultAsync(x => x.Id == acc.pfid, ct);
            if (pf == null) return;

            var recipients = financialExperts.Select(user => user.Id).Append(pf.UserCreatorID).Append(taskCreator?.Id);
            var sources = new List<RecordAccessTarget> { new("Carizo"), new("Accountancy", acc.Id), new("PreFactor", pf.Id) };
            if (pf.CustomerId is Guid customerId) sources.Add(new("Customer", customerId));
            var allowed = await access.AllowedRecipientsAsync(recipients, sources, ct);
            if (allowed.Count == 0) return;
            financialExperts = financialExperts.Where(user => allowed.Contains(user.Id)).ToList();

            var task = CreateTask(acc, taskCreator, pf, isUpdatedAcc);
            if (taskCreator == null || !allowed.Contains(taskCreator.Id))
            {
                task.AssignUser = null;
                task.AssignUserId = null;
            }

            var carizos = new List<Core.Domain.Carizos.Entities.Carizo>();
            var taskUsers = new List<TaskUser>();

            AddFinancialUsers(task, financialExperts, carizos, taskUsers);
            if (Guid.TryParse(pf.UserCreatorID, out _) && allowed.Contains(pf.UserCreatorID))
                AddPrefactorCreator(task, acc, pf, financialExperts, carizos, taskUsers);

            task.TaskUsers = taskUsers;
            carizos.Add(task);

            await db.Carizos.AddRangeAsync(carizos, ct);
        }

        private async Task<AppUser> GetTaskCreator()
        {
            const string SaleAdminPositionId = "36938255-50af-491f-b0df-a5c4079fefd8";
            var creator = await udb.Users.FirstOrDefaultAsync(x => x.PositionId == Guid.Parse(SaleAdminPositionId));

            return creator;
        }

        private Core.Domain.Carizos.Entities.Carizo CreateTask(Accountancy ac, AppUser taskCreator, PreFactor pf, bool isUpdatedAcc)
        {
            var hasVosolDate = ac.PayType is PayTypeEnum.چکی or PayTypeEnum.اعتباری;

            var task = new Core.Domain.Carizos.Entities.Carizo {
                Id = Guid.NewGuid(),

                TaskType = TaskTypeEnum.اشتراکی,
                TaskTypeTxt = nameof(TaskTypeEnum.اشتراکی),

                Remind = true,
                RemindTime = hasVosolDate ? "08:00" : DateTime.Now.ToString("HH:mm"),
                RemindDismiss = !hasVosolDate,

                Date = hasVosolDate ? ac.VosolDate : dts.GetDatePersian(),
                DateMiladi = hasVosolDate ? dts.GetDateMiladi(ac.VosolDate) : DateTime.Now,

                Repeat = true,
                RepeatType = "daily",
                RepeatTypeTxt = "هرروز",
                RepeatUntil = "همیشه",

                TaskStatus = false,

                AssignUser = taskCreator?.FullName ?? "سیستم",
                AssignUserId = taskCreator?.Id,

                UserCreator = taskCreator?.FullName ?? "سیستم",
                UserCreatorID = taskCreator?.Id,

                EntityType = "Acc",
                EntityId = ac.Id,

                Systematic = true,

                Title = (isUpdatedAcc ? "اصلاحیه " : "") + $"{ac.AccTypeTxt} {ac.PayTypeTxt}",
                Description = CreateDescription(ac, pf, hasVosolDate),
            };

            task.ShareTaskId = task.Id;

            return task;
        }

        private static string CreateDescription(Accountancy ac, PreFactor pf, bool hasVosolDate)
        {
            var description =
                $"یک {System.Net.WebUtility.HtmlEncode(ac.AccTypeTxt)} بابت پیش‌فاکتور شماره " +
                $"<span class='hoverLink' onclick='ShowPreviewPfactor(\"{pf.Id}\")'>" +
                $"{pf.SerialNumber}</span> مشتری " +
                $"<span class='hoverLink' onclick='openCustomerProfile(\"{pf.CustomerId}\")'>" +
                $"{System.Net.WebUtility.HtmlEncode(pf.AgentName)} {System.Net.WebUtility.HtmlEncode(pf.Customer)}</span> توسط کارشناس " +
                $"<b>{System.Net.WebUtility.HtmlEncode(ac.UserCreator)}</b>";

            description += hasVosolDate
                ? $" با تاریخ وصول <b>{System.Net.WebUtility.HtmlEncode(ac.VosolDate)}</b> ثبت شده است."
                : " ثبت شده است.";

            return description;
        }


        private static void AddFinancialUsers(Core.Domain.Carizos.Entities.Carizo task, IList<AppUser> financialExperts, List<Core.Domain.Carizos.Entities.Carizo> carizos, List<TaskUser> taskUsers)
        {
            foreach (var user in financialExperts ?? [])
            {
                var userId = Guid.Parse(user.Id);

                taskUsers.Add(new TaskUser {
                    TaskId = task.Id,
                    UserId = userId,
                    FullName = user.FullName
                });

                var clone = task.Clone();

                clone.Systematic = true;
                clone.ShareTaskId = task.Id;
                clone.AssignUser = user.FullName;
                clone.AssignUserId = user.Id;

                carizos.Add(clone);
            }
        }


        private static void AddPrefactorCreator(Core.Domain.Carizos.Entities.Carizo task, Accountancy ac, PreFactor pf, IList<AppUser> financialExperts, List<Core.Domain.Carizos.Entities.Carizo> carizos,
            List<TaskUser> taskUsers)
        {
            if (ac.PayType != PayTypeEnum.اعتباری && ac.PayType != PayTypeEnum.چکی) return;

            var financialUserIds = financialExperts.Select(x => x.Id).ToHashSet();

            if (financialUserIds.Contains(pf.UserCreatorID)) return;

            taskUsers.Add(new TaskUser {
                TaskId = task.Id,
                UserId = Guid.Parse(pf.UserCreatorID),
                FullName = pf.UserCreator
            });

            var clone = task.Clone();

            clone.Systematic = true;
            clone.ShareTaskId = task.Id;
            clone.AssignUser = pf.UserCreator;
            clone.AssignUserId = pf.UserCreatorID;

            carizos.Add(clone);
        }


        public async Task<bool> RemoveAccountancyTasks(Guid accId)
        {
            var oldCarizos = await db.Carizos
                .Where(x => x.EntityId == accId)
                .ToListAsync();

            if (oldCarizos.Count == 0)
                return false;

            db.Carizos.RemoveRange(oldCarizos);

            return true;
        }


/*
        public async Task<List<Carizo>> TaskReciveAmountPrefctor0(Accountancy ac, InvoiceTypeEnum type) //1-prefactor 2-factor
        {
            var oldCarizos = await db.Carizos.Where(f => f.EntityId == ac.Id).ToListAsync();
            var isUpdatedAcc = false;
            if (oldCarizos.Count != 0)
            {
                isUpdatedAcc = true;
                db.Carizos.RemoveRange(oldCarizos);
            }

            //var user = userManager.GetUserAsync(httpContextAccessor.HttpContext.User).Result;
            var allMali = userManager.GetUsersInRoleAsync("کارشناس مالی").Result;


            var selAdmin = await udb.Users.Where(f => f.PositionId == Guid.Parse("36938255-50af-491f-b0df-a5c4079fefd8")).FirstOrDefaultAsync();

            if (type == InvoiceTypeEnum.پیش_فاکتور) //preFactor
            {
                var pf = await db.PreFactors.FirstOrDefaultAsync(f => f.Id == ac.pfid);

                List<Carizo> carizos = [];

                var _Task = new Carizo {
                    Id = Guid.NewGuid(),
                    TaskType = TaskTypeEnum.اشتراکی,
                    TaskTypeTxt = nameof(TaskTypeEnum.اشتراکی),
                    Remind = true,
                    RemindDismiss = true,
                    Repeat = true,
                    RepeatType = "daily",
                    RepeatTypeTxt = "هرروز",
                    TaskStatus = false,
                    AssignUser = selAdmin.FullName,
                    AssignUserId = selAdmin.Id,
                    UserCreator = selAdmin.FullName,
                    UserCreatorID = selAdmin.Id,
                    RepeatUntil = "همیشه",
                    EntityType = "Acc",
                    EntityId = ac.Id,
                    Systematic = true
                };


                _Task.ShareTaskId = _Task.Id;

                if (ac.AccType == AcEnum.واریزی) //AccEnum  واریزی
                {
                    switch (ac.PayType)
                    {
                        case PayTypeEnum.نقدی:
                            _Task.Title = !isUpdatedAcc ? "واریزی نقدی" : "اصلاحیه واریزی نقدی";
                            _Task.Description = "یک پرداختی بابت پیش فاکتور شماره " + "<span class='hoverLink' onclick='ShowPreviewPfactor(\"" +
                                                pf.Id + "\")'>" + pf.SerialNumber + "</span>" + " مشتری " +
                                                "<span class='hoverLink' onclick='openCustomerProfile(\"" + pf.CustomerId + "\")'>" + pf.AgentName +
                                                " " + pf.Customer + "</span>" + " توسط کارشناس " + "<b>" + ac.UserCreator + "</b>" + " ثبت شده است.";
                            _Task.Date = dts.GetDatePersian();
                            _Task.RemindTime = DateTime.Now.ToString("HH:mm");
                            _Task.DateMiladi = DateTime.Now;
                            _Task.Remind = true;
                            break;

                        case PayTypeEnum.تهاتری:
                            _Task.Title = !isUpdatedAcc ? "واریزی تهاتری" : "اصلاحیه واریزی تهاتری";
                            _Task.Description = "یک پرداختی بابت پیش فاکتور شماره " + "<span class='hoverLink' onclick='ShowPreviewPfactor(\"" +
                                                pf.Id + "\")'>" + pf.SerialNumber + "</span>" + " مشتری " +
                                                "<span class='hoverLink' onclick='openCustomerProfile(\"" + pf.CustomerId + "\")'>" + pf.AgentName +
                                                " " + pf.Customer + "</span>" + " توسط کارشناس " + "<b>" + ac.UserCreator + "</b>" + " ثبت شده است.";
                            _Task.Date = dts.GetDatePersian();
                            _Task.RemindTime = DateTime.Now.ToString("HH:mm");
                            _Task.DateMiladi = DateTime.Now;
                            _Task.Remind = true;
                            break;

                        case PayTypeEnum.چکی:
                            _Task.Title = !isUpdatedAcc ? "واریزی چک" : "اصلاحیه واریزی چک";
                            _Task.Description = "یک چک بابت پیش فاکتور شماره " + "<span class='hoverLink' onclick='ShowPreviewPfactor(\"" + pf.Id +
                                                "\")'>" + pf.SerialNumber + "</span>" + " مشتری " +
                                                "<span class='hoverLink' onclick='openCustomerProfile(\"" + pf.CustomerId + "\")'>" + pf.AgentName +
                                                " " + pf.Customer + "</span>" + " توسط کارشناس " + "<b>" + ac.UserCreator + "</b>" + " تاریخ وصول " +
                                                "<b>" + ac.VosolDate + "</b>" + " ثبت شده است.";
                            _Task.Date = ac.VosolDate;
                            _Task.RemindTime = "08:00";
                            _Task.DateMiladi = dts.GetDateMiladi(ac.VosolDate);
                            _Task.Remind = true;
                            _Task.RemindDismiss = false;
                            break;

                        case PayTypeEnum.اعتباری:
                            _Task.Title = !isUpdatedAcc ? "واریزی اعتباری" : "اصلاحیه واریزی اعتباری";
                            _Task.Description = "یک پرداختی اعتباری بابت پیش فاکتور شماره " +
                                                "<span class='hoverLink' onclick='ShowPreviewPfactor(\"" + pf.Id + "\")'>" + pf.SerialNumber +
                                                "</span>" + " مشتری " + "<span class='hoverLink' onclick='openCustomerProfile(\"" + pf.CustomerId +
                                                "\")'>" + pf.AgentName + " " + pf.Customer + "</span>" + " توسط کارشناس " + "<b>" + ac.UserCreator +
                                                "</b>" + " تاریخ وصول " + "<b>" + ac.VosolDate + "</b>" + " ثبت شده است.";
                            _Task.Date = ac.VosolDate;
                            _Task.RemindTime = "08:00";
                            _Task.DateMiladi = dts.GetDateMiladi(ac.VosolDate);
                            _Task.Remind = true;
                            _Task.RemindDismiss = false;
                            break;
                    }
                }

                if (ac.AccType == AcEnum.برگشتی) //AccEnum برگشتی
                {
                    switch (ac.PayType)
                    {
                        case PayTypeEnum.نقدی:
                            _Task.Title = !isUpdatedAcc ? "برگشتی نقدی" : "اصلاحیه برگشتی نقدی";
                            _Task.Description = "یک برگشتی بابت پیش فاکتور شماره " + "<span class='hoverLink' onclick='ShowPreviewPfactor(\"" +
                                                pf.Id + "\")'>" + pf.SerialNumber + "</span>" + " مشتری " +
                                                "<span class='hoverLink' onclick='openCustomerProfile(\"" + pf.CustomerId + "\")'>" + pf.AgentName +
                                                " " + pf.Customer + "</span>" + " توسط کارشناس " + "<b>" + ac.UserCreator + "</b>" + " ثبت شده است.";
                            _Task.Date = dts.GetDatePersian();
                            _Task.RemindTime = DateTime.Now.ToString("HH:mm");
                            _Task.DateMiladi = DateTime.Now;
                            _Task.Remind = true;
                            break;

                        case PayTypeEnum.تهاتری:
                            _Task.Title = !isUpdatedAcc ? "برگشتی تهاتری" : "اصلاحیه برگشتی تهاتری";
                            _Task.Description = "یک برگشتی بابت پیش فاکتور شماره " + "<span class='hoverLink' onclick='ShowPreviewPfactor(\"" +
                                                pf.Id + "\")'>" + pf.SerialNumber + "</span>" + " مشتری " +
                                                "<span class='hoverLink' onclick='openCustomerProfile(\"" + pf.CustomerId + "\")'>" + pf.AgentName +
                                                " " + pf.Customer + "</span>" + " توسط کارشناس " + "<b>" + ac.UserCreator + "</b>" + " ثبت شده است.";
                            _Task.Date = dts.GetDatePersian();
                            _Task.RemindTime = DateTime.Now.ToString("HH:mm");
                            _Task.DateMiladi = DateTime.Now;
                            _Task.Remind = true;
                            break;

                        case PayTypeEnum.چکی:
                            _Task.Title = !isUpdatedAcc ? "برگشتی چک" : "اصلاحیه برگشتی چک";
                            _Task.Description = "یک چک برگشتی بابت پیش فاکتور شماره " + "<span class='hoverLink' onclick='ShowPreviewPfactor(\"" +
                                                pf.Id + "\")'>" + pf.SerialNumber + "</span>" + " مشتری " +
                                                "<span class='hoverLink' onclick='openCustomerProfile(\"" + pf.CustomerId + "\")'>" + pf.AgentName +
                                                " " + pf.Customer + "</span>" + " توسط کارشناس " + "<b>" + ac.UserCreator + "</b>" + " تاریخ وصول " +
                                                "<b>" + ac.VosolDate + "</b>" + " ثبت شده است.";
                            _Task.Date = ac.VosolDate;
                            _Task.RemindTime = "08:00";
                            _Task.DateMiladi = dts.GetDateMiladi(ac.VosolDate);
                            _Task.Remind = true;
                            break;

                        case PayTypeEnum.اعتباری:
                            _Task.Title = !isUpdatedAcc ? "برگشتی اعتباری" : "اصلاحیه برگشتی اعتباری";
                            _Task.Description = "یک برگشتی اعتباری بابت پیش فاکتور شماره " +
                                                "<span class='hoverLink' onclick='ShowPreviewPfactor(\"" + pf.Id + "\")'>" + pf.SerialNumber +
                                                "</span>" + " مشتری " + "<span class='hoverLink' onclick='openCustomerProfile(\"" + pf.CustomerId +
                                                "\")'>" + pf.AgentName + " " + pf.Customer + "</span>" + " توسط کارشناس " + "<b>" + ac.UserCreator +
                                                "</b>" + " تاریخ وصول " + "<b>" + ac.VosolDate + "</b>" + " ثبت شده است.";
                            _Task.Date = ac.VosolDate;
                            _Task.RemindTime = "08:00";
                            _Task.DateMiladi = dts.GetDateMiladi(ac.VosolDate);
                            _Task.Remind = true;
                            break;
                    }
                }

                List<TaskUser> tu = [];

                foreach (var item in allMali)
                {
                    tu.Add(new TaskUser {
                        TaskId = _Task.Id,
                        UserId = Guid.Parse(item.Id),
                        FullName = item.FullName
                    });

                    var cl = _Task.Clone();
                    cl.Systematic = true;
                    cl.ShareTaskId = _Task.Id;
                    cl.AssignUser = item.FullName;
                    cl.AssignUserId = item.Id;

                    carizos.Add(cl);
                }

                if (ac.PayType == PayTypeEnum.اعتباری || ac.PayType == PayTypeEnum.چکی)
                {
                    if (!allMali.Select(f => f.Id).Contains(pf.UserCreatorID))
                    {
                        tu.Add(new TaskUser {
                            TaskId = _Task.Id,
                            UserId = Guid.Parse(pf.UserCreatorID),
                            FullName = pf.UserCreator
                        });

                        var cl2 = _Task.Clone();
                        cl2.Systematic = true;
                        cl2.ShareTaskId = _Task.Id;
                        cl2.AssignUser = pf.UserCreator;
                        cl2.AssignUserId = pf.UserCreatorID;

                        carizos.Add(cl2);
                    }
                }


                _Task.TaskUsers = tu;
                carizos.Add(_Task);

                return carizos;
            }

            return null;
        }
*/
    }
}
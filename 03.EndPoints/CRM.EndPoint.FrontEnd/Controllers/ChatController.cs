using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.Attachments.Enum;
using CRM.Core.Domain.Attachments.Entities;
using CRM.Core.Domain.AccessCatalog.Repositories;
using Microsoft.Extensions.Configuration;
using CRM.Core.Domain.Chats.Entities;
using CRM.EndPoint.FrontEnd.IServices.PushNotification;
using CRM.EndPoint.FrontEnd.Models.Chat;
using CRM.EndPoint.FrontEnd.Models.PushNotification;
using CRM.EndPoint.FrontEnd.Services;
using CRM.EndPoint.FrontEnd.Services.SignalR;
using CRM.EndPoint.FrontEnd.Security;
using CRM.Infrastructures.Sql;
using Generics.Infrastructures.Sql;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CRM.EndPoint.FrontEnd.Controllers;

[Authorize]
[CatalogPermission("Chat")]
public class ChatController : Controller {
    private readonly DateTimeServices dtService;
    private readonly CRMContextDb db;
    private readonly UserContextDb udb;
    private readonly UserManager<AppUser> userManager;
    private readonly FileSaver fileSaver;
    private readonly IHubContext<TaskHub> hub;
    private readonly IPushQueue pushQueue;
    private readonly DocumentAccessPolicy access;
    private static readonly HashSet<string> AllowedAttachmentExtensions = new(StringComparer.OrdinalIgnoreCase)
    { "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "txt", "jpg", "jpeg", "png", "gif", "webp", "jfif", "zip", "rar", "7z", "sql", "csv" };

    public ChatController(DateTimeServices dtService, CRMContextDb db, UserContextDb udb, UserManager<AppUser> userManager, FileSaver fileSaver,
        IHubContext<TaskHub> hub, IPushQueue pushQueue, DocumentAccessPolicy access)
    {
        this.dtService = dtService;
        this.db = db;
        this.udb = udb;
        this.userManager = userManager;
        this.fileSaver = fileSaver;
        this.hub = hub;
        this.pushQueue = pushQueue;
        this.access = access;
    }


    [Authorize]
    [HttpGet]
    public IActionResult Main()
    {
        return View();
    }


    [CatalogPermission("Chat", "Create")]
    public async Task<IActionResult> GetSalesExperts(string mobile)
    {
        var salesExpert = (await userManager.GetUsersInRoleAsync("کارشناس فروش")).Select(u => new {
            u.Id,
            u.FullName,
            u.PersonImageUrl
        }).ToArray();

        return Ok(salesExpert);
    }


    [Authorize]
    public async Task<IActionResult> ShowListChats()
    {
        var fromUser = await userManager.GetUserAsync(HttpContext.User);
        if (fromUser == null) return Unauthorized();

        var mainChats = await db.MainChats
            .Where(f => f.FromUserId == fromUser.Id || f.ToUserId == fromUser.Id)
            .OrderByDescending(f => f.ModifyDate)
            .Include(f => f.Chats)
            .ToListAsync();


        var chatList = new List<ShowListChats>();
        foreach (var item in mainChats)
        {
            var targetUserId = fromUser?.Id == item.ToUserId ? item.FromUserId : item.ToUserId;
            var targetUserTxt = fromUser?.Id == item.ToUserId ? item.FromUserTxt : item.ToUserTxt;
            var userImage = await udb.Users.Where(f => f.Id == targetUserId).Select(u => u.PersonImageUrl).FirstOrDefaultAsync();
            var chat = new ShowListChats {
                FullName = targetUserTxt,
                PersonImageUrl = userImage,
                MainChatId = item.Id,
                CountNotRead = item.Chats.Count(f => f.UserCreatorID != fromUser?.Id && !f.Read)
            };
            chatList.Add(chat);
        }

        return Ok(chatList);
    }

    [Authorize]
    public async Task<IActionResult> ShowChat(Guid mainChatId)
    {
        var fromUser = await userManager.GetUserAsync(HttpContext.User);
        if (fromUser == null) return Unauthorized();

        var mainChat = await db.MainChats
            .Include(x => x.Chats.OrderBy(c => c.CreateDate))
            .FirstOrDefaultAsync(x => x.Id == mainChatId);

        if (mainChat == null) return NotFound();
        if (mainChat.FromUserId != fromUser.Id && mainChat.ToUserId != fromUser.Id) return Forbid();

        var userIds = mainChat.Chats.Select(x => x.UserCreatorID).Distinct().ToList();
        var userImages = await udb.Users
            .Where(x => userIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.PersonImageUrl);

        var chatIds = mainChat.Chats.Select(x => x.Id).ToList();
        var attachmentQuery = db.Attachments.AsNoTracking().Where(x => !x.IsDeleted && x._AttachType == _AttachType.Chat && x.EntityId.HasValue && chatIds.Contains(x.EntityId.Value));
        var attachments = await (await access.ApplyAsync(attachmentQuery, "View", HttpContext.RequestAborted))
            .Select(x => new { x.EntityId, x.OriginalFilename, x.FileSize, x.Url })
            .ToListAsync(HttpContext.RequestAborted);

        // Do not render a delete action when any attachment of the message is denied.
        var blockedDeleteMessageIds = new HashSet<Guid>();
        if (await access.HasAsync("Chat", "Delete", HttpContext.RequestAborted))
        {
            var ownChatIds = mainChat.Chats.Where(message => message.UserCreatorID == fromUser.Id)
                .Select(message => message.Id).ToArray();
            if (ownChatIds.Length > 0)
            {
                var files = await attachmentQuery.Where(file => ownChatIds.Contains(file.EntityId.Value))
                    .Select(file => new { file.Id, file.EntityId }).ToListAsync(HttpContext.RequestAborted);
                var allowed = await access.AllowedIdsAsync("Attachment", "Delete", files.Select(file => file.Id),
                    HttpContext.RequestAborted);
                blockedDeleteMessageIds.UnionWith(files.Where(file => !allowed.Contains(file.Id))
                    .Select(file => file.EntityId.Value));
            }
        }

        var firstUnreadChatId = mainChat.Chats
            .Where(x => !x.Read && x.UserCreatorID != fromUser.Id)
            .Select(x => x.Id)
            .FirstOrDefault();


        var hasUnreadChats = false;
        foreach (var chat in mainChat.Chats)
        {
            userImages.TryGetValue(chat.UserCreatorID, out var image);
            chat.UserImage = image;

            var attachment = attachments.FirstOrDefault(x => x.EntityId == chat.Id);

            chat.FileName = attachment?.OriginalFilename ?? Path.GetFileName(attachment?.Url);
            chat.FileSize = FileSaver.FormatFileSize(attachment?.FileSize);

            if (!chat.Read && chat.UserCreatorID != fromUser.Id)
            {
                chat.Read = true;
                hasUnreadChats = true;
            }
        }

        if (hasUnreadChats)
        {
            mainChat.ReminderSentUserId = null;
            mainChat.ReminderSentDate = null;


            var updateUserId = mainChat.FromUserId == fromUser.Id ? mainChat.ToUserId : mainChat.FromUserId;
            await db.SaveChangesAsync();
            if (await CanReceiveChatAsync(updateUserId))
                await hub.Clients.User(updateUserId).SendAsync("UpdateChat", mainChat.Id);
        }


        HttpContext.Session.SetString("mainChatId", mainChat.Id.ToString());

        // The view consumes only authorized file URLs, never the tracked message's raw file address.
        var authorizedFileUrls = attachments.Where(file => file.EntityId.HasValue && !string.IsNullOrEmpty(file.Url))
            .GroupBy(file => file.EntityId.Value).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Url);

        var groups = mainChat.Chats
            .GroupBy(x => x.CreateDate.Date)
            .Select(g => new ChatGroupVModel {
                DateTitle = GetChatDateTitle(g.Key),
                Chats = g.ToList()
            })
            .ToList();

        var vm = new ShowChatVModel {
            MainChat = mainChat,
            Groups = groups,
            CurrentUserId = fromUser.Id,
            FirstUnreadChatId = firstUnreadChatId,
            AuthorizedFileUrls = authorizedFileUrls,
            AttachmentBlockedDeleteMessageIds = blockedDeleteMessageIds
        };

        return PartialView(vm);
    }


    private string GetChatDateTitle(DateTime? date)
    {
        if (date == null) return "";

        var today = DateTime.Today;

        if (date.Value.Date == today)
            return "امروز";

        if (date.Value.Date == today.AddDays(-1))
            return "دیروز";

        return dtService.GetDatePersian(date.Value);
    }


    [Authorize]
    [CatalogPermission("Chat", "Create")]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateMainChat(string toUserId, string toUserTxt)
    {
        var user = await udb.Users.Where(f => f.Id == toUserId || f.PhoneNumber == toUserId).AsNoTracking().FirstOrDefaultAsync();
        if (user != null)
        {
            toUserId = user.Id;
            toUserTxt = user.FullName;
        }

        var fromUser = await userManager.GetUserAsync(HttpContext.User);
        if (fromUser == null) return Unauthorized();
        if (user == null || !await CanReceiveChatAsync(user.Id)) return Forbid();
        if (string.IsNullOrEmpty(toUserTxt))
            toUserTxt = toUserId;


        var mainChat = await db.MainChats.Where(f =>
            (f.FromUserId == fromUser.Id && f.ToUserId == toUserId)
            || (f.ToUserId == fromUser.Id && f.FromUserId == toUserId)
        ).OrderBy(f => f.CreateDate).Include(f => f.Chats).FirstOrDefaultAsync();

        if (mainChat == null)
        {
            mainChat = new MainChat {
                FromUserId = fromUser.Id,
                FromUserTxt = fromUser.FullName,
                ToUserId = toUserId,
                ToUserTxt = toUserTxt,
            };
            db.MainChats.Add(mainChat);
            await db.SaveChangesAsync();
        }

        HttpContext.Session.SetString("mainChatId", mainChat.Id.ToString());
        return Ok(mainChat.Id);
    }


    [Authorize]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SendChat([FromBody] SendChatVModel model)
    {
        if (model == null) return BadRequest();
        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            var fromUser = await userManager.GetUserAsync(HttpContext.User);
            if (fromUser == null) return Unauthorized();

            var mainChatIdStr = HttpContext.Session.GetString("mainChatId");
            if (!Guid.TryParse(mainChatIdStr, out var mainChatId)) return BadRequest();
            var mainChat = await db.MainChats.FirstOrDefaultAsync(f => f.Id == mainChatId);
            if (mainChat == null) return NotFound();
            if (mainChat.FromUserId != fromUser.Id && mainChat.ToUserId != fromUser.Id) return Forbid();
            if (model.Chat == null) return BadRequest();
            if (!await access.HasAsync("Chat", model.Chat.Id == Guid.Empty ? "Create" : "Edit", HttpContext.RequestAborted)) return Forbid();

            // EDIT
            if (model.Chat?.Id != Guid.Empty)
            {
                return await EditChat(model.Chat, mainChat, fromUser, transaction);
            }

            // ADD
            var text = model.Chat?.Text?.Trim();
            var chats = new List<Chat>();

            if (model.Attachments?.Any() == true)
            {
                // Persist canonical message parents in this transaction before authorizing files.
                if (model.Attachments.Any(file => file == null || file.Id != Guid.Empty || file.IsDeleted)) return BadRequest();
                foreach (var input in model.Attachments)
                {
                    var message = new Chat {
                        Id = Guid.NewGuid(), UserCreatorID = fromUser.Id, UserCreator = fromUser.FullName,
                        MainChatId = mainChatId, Text = text
                    };
                    db.Chats.Add(message);
                    chats.Add(message);
                }
                await db.SaveChangesAsync(HttpContext.RequestAborted);
                var prepared = new List<Attachment>();
                var index = 0;
                foreach (var input in model.Attachments)
                {
                    var changes = await access.PrepareAttachmentChangesAsync(chats[index++].Id, _AttachType.Chat,
                        new[] { input }, fromUser.FullName, HttpContext.RequestAborted);
                    if (changes == null || changes.Count != 1) return Forbid();
                    prepared.Add(changes[0]);
                }
                if (!await access.IsWriteAuthorityCurrentAsync(HttpContext.RequestAborted)) return Forbid();
                var attachments = fileSaver.SaveAttachments(prepared, _AttachType.Chat, removeFile: false);
                for (var i = 0; i < attachments.Count; i++)
                    chats[i].FileAddress = attachments[i].Url;
                db.Attachments.AddRange(attachments);
            } else
            {
                chats.Add(new Chat {
                    UserCreatorID = fromUser.Id,
                    UserCreator = fromUser.FullName,
                    MainChatId = mainChatId,
                    Text = text
                });
            }

            if (model.Attachments?.Any() != true) db.Chats.AddRange(chats);


            if (mainChat != null)
            {
                mainChat.ModifyDate = DateTime.Now;
                mainChat.ModifyDateTxt = dtService.GetDateTimePersian();
            }

            if (!await access.IsWriteAuthorityCurrentAsync(HttpContext.RequestAborted)) return Forbid();
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            await SendChatNotification(mainChat, fromUser, text);

            return Ok(mainChatId);
        }
        catch (Exception e)
        {
            await transaction.RollbackAsync();
            Console.WriteLine(e);
            throw;
        }
    }

    [Authorize]
    private async Task<IActionResult> EditChat(Chat editedChat, MainChat mainChat, AppUser fromUser, IDbContextTransaction transaction)
    {
        var chat = await db.Chats.FirstOrDefaultAsync(x => x.Id == editedChat.Id);

        if (chat == null) return NotFound("رکوردی یافت نشد!");
        if (chat.MainChatId != mainChat.Id || chat.UserCreatorID != fromUser.Id) return Forbid();

        chat.Text = editedChat?.Text?.Trim();
        chat.IsEdited = true;
        chat.EditDate = DateTime.Now;
        chat.EditDateTxt = dtService.GetDateTimePersian();

        await db.SaveChangesAsync();

        if (mainChat != null)
        {
            var updateUserId = mainChat.FromUserId == fromUser?.Id ? mainChat.ToUserId : mainChat.FromUserId;
            if (await CanReceiveChatAsync(updateUserId))
                await hub.Clients.User(updateUserId).SendAsync("UpdateChat", mainChat.Id);
        }

        await transaction.CommitAsync();
        return Ok();
    }

    private async Task SendChatNotification(MainChat mainChat, AppUser fromUser, string text)
    {
        if (mainChat == null) return;
        var notifUserId = mainChat.FromUserId == fromUser?.Id ? mainChat.ToUserId : mainChat.FromUserId;

        if (!await CanReceiveChatAsync(notifUserId)) return;

        const int maxLength = 50;
        var displayText = "";
        if (!string.IsNullOrEmpty(text))
        {
            displayText = text.Length > maxLength ? $"{text[..maxLength]}..." : text;
        } else if (mainChat.Chats.Any(f => f.FileAddress != null))
        {
            displayText = "فایل";
        }

        await hub.Clients.User(notifUserId).SendAsync("NotifChat", mainChat.Id, $"{fromUser?.FullName}: {displayText}".Trim());

        pushQueue?.Enqueue(new PushQueueItem {
            UserId = notifUserId,
            Title = "پیام‌رسان",
            Body = "پیام جدیدی دارید.",
            Url = "/Chat/Main",
            Tag = "chat"
        });
    }

    private async Task<bool> CanReceiveChatAsync(string userId) => !string.IsNullOrWhiteSpace(userId) &&
        (await access.AllowedRecipientsAsync([userId], [new("Chat")], HttpContext.RequestAborted)).Contains(userId);

    [Authorize]
    [CatalogPermission("Chat", "Delete")]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteChat(Guid id)
    {
        try
        {
            var user = await userManager.GetUserAsync(HttpContext.User);
            var item = await db.Chats.FirstOrDefaultAsync(f => f.Id == id);
            if (item == null) return NotFound("رکوردی یافت نشد!");
            if (user == null) return Unauthorized();
            if (item.UserCreatorID != user.Id || !await db.MainChats.AnyAsync(c => c.Id == item.MainChatId &&
                (c.FromUserId == user.Id || c.ToUserId == user.Id))) return Forbid();

            var attached = await db.Attachments.Where(f => !f.IsDeleted && f._AttachType == _AttachType.Chat && f.EntityId == item.Id)
                .ToListAsync(HttpContext.RequestAborted);
            var allowedFiles = await access.AllowedIdsAsync("Attachment", "Delete", attached.Select(f => f.Id), HttpContext.RequestAborted);
            if (attached.Any(f => !allowedFiles.Contains(f.Id)) ||
                !await access.IsWriteAuthorityCurrentAsync(HttpContext.RequestAborted)) return Forbid();
            item.IsDeleted = true;
            item.ModifyDate = DateTime.Now;
            item.ModifyDateTxt = dtService.GetDateTimePersian();
            item.UserModify = user.FullName;
            item.UserModifyID = user.Id;

            foreach (var att in attached)
            {
                att.IsDeleted = true;
                att.ModifyDate = DateTime.Now;
                att.ModifyDateTxt = dtService.GetDateTimePersian();
                att.UserModify = user.FullName;
                att.UserModifyID = user.Id;
            }

            await db.SaveChangesAsync();
            return Ok();
        }
        catch (Exception e)
        {
            return BadRequest();
        }
    }
}

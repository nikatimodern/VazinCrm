using CRM.EndPoint.FrontEnd.Models.Access;
using CRM.Core.Domain.Supplies.Rules;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CRM.Core.Domain.AppUsers.Entities;
using CRM.Core.Domain.LogSystems.Entities;
using CRM.Core.Domain.Warehouses.Entities;
using CRM.Core.Domain.Warehouses.Enums;
using CRM.Core.Domain.Warehouses.Repositories;
using CRM.EndPoint.FrontEnd.IServices.ViewRender;
using CRM.EndPoint.FrontEnd.Models.Supply;
using CRM.EndPoint.FrontEnd.Models.Warehouse;
using CRM.EndPoint.FrontEnd.Services.Extensions;
using CRM.EndPoint.FrontEnd.Services;
using CRM.EndPoint.FrontEnd.Security;
using System.Threading;
using CRM.EndPoint.FrontEnd.Services.LogSystem;
using CRM.Framework;
using CRM.Infrastructures.Sql;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CRM.EndPoint.FrontEnd.Controllers;

[Authorize(Policy = "NotCustomerOnly")]
public class WarehouseController(CRMContextDb db, UserManager<AppUser> userManager, LogSystemService logSystemService, IViewRenderService vrs, IWarehouseRepository warehouseRepository, DocumentAccessPolicy access)
    : Controller {

    private CancellationToken Ct => HttpContext.RequestAborted;
    private Task<bool> Can(string entity, string action, Guid id) => access.CanAsync(entity, action, id, Ct);
    private Task<bool> Has(string entity, string action) => access.HasAsync(entity, action, Ct);

    private async Task<bool> CanVoucherProducts(Guid warehouseId, IEnumerable<Guid> ids)
    {
        var distinct = ids.Distinct().ToArray();
        if (distinct.Length == 0 || !await Can("Warehouse", "View", warehouseId)) return false;
        var visible = await access.ApplyAsync(db.WarehouseProducts.AsNoTracking(), "View", Ct);
        return await visible.CountAsync(p => distinct.Contains(p.Id) && p.WarehouseId == warehouseId, Ct) == distinct.Length;
    }

    private async Task<bool> CanVoucherAction(Guid id, string action)
    {
        if (!await Can("WarehouseVoucher", action, id)) return false;
        var voucher = await db.WarehouseVouchers.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id, Ct);
        if (voucher == null) return false;
        var ids = await db.WarehouseProductVouchers.AsNoTracking().Where(p => p.WarehouseVoucherId == id).Select(p => p.WarehouseProductId).ToListAsync(Ct);
        return await CanVoucherProducts(voucher.WarehouseId, ids);
    }

    private const string SystemWarehouseMessage = "عملیات دستی انبار اصلی نیازمند مجوز مدیریت انبار سیستمی است.";

    private async Task<bool> IsManualWriteBlockedAsync(Guid? warehouseId = null, Guid[] productIds = null,
        Guid? voucherId = null, Guid? transactionId = null) =>
        await Has("Warehouse", "ManageSystem") ? false :
            await warehouseRepository.IsManualWriteBlockedAsync(warehouseId, productIds ?? [],
                voucherId, transactionId, HttpContext.RequestAborted);

    /*--------------------------------- warehouse ----------------------------------*/

    public async Task<IActionResult> Index()
    {
        if (!await access.HasViewAsync("Warehouse", Ct)) return Forbid();
        var warehouses = await GetAllWarehouses();
        return View(warehouses);
    }

    private async Task<WarehousePageVModel> GetAllWarehouses()
    {
        var isManager = await access.HasAnyAsync("Warehouse", "ManageUsers", Ct) || await access.HasAnyAsync("Warehouse", "Edit", Ct) || await access.HasAnyAsync("Warehouse", "Delete", Ct) || await Has("Warehouse", "Create");

        var query = await access.ApplyAsync(db.Warehouses.AsNoTracking(), "View", Ct);
        var products = await access.ApplyAsync(db.WarehouseProducts.AsNoTracking(), "View", Ct);


        var warehouses = await query
            .Select(x => new WarehouseDataVModel {
                Warehouse = x,
                WarehouseProductsCount = products.Count(p => p.WarehouseId == x.Id),
                UserIds = x.WarehouseUsers.Select(x => x.UserId).ToList(),
            })
            .ToListAsync();

        var userIds = warehouses.SelectMany(x => x.UserIds).Distinct().ToList();

        var userMap = await userManager.Users
            .Where(x => userIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.FullName);

        warehouses.ForEach(x =>
            x.UserNames = x.UserIds
                .Where(userMap.ContainsKey)
                .Select(id => userMap[id])
                .ToList());

        return new WarehousePageVModel {
            Warehouses = warehouses,
            IsManager = isManager
        };
    }


    public async Task<IActionResult> GetAllWarehousesPartial()
    {
        if (!await access.HasViewAsync("Warehouse", Ct)) return Forbid();
        var warehouses = await GetAllWarehouses();
        return PartialView(warehouses);
    }


    [HttpPost]
    public async Task<IActionResult> AddWarehouse([FromBody] WarehouseVModel model)
    {
        if (model == null) return BadRequest();
        if (model.Id == Guid.Empty ? !await Has("Warehouse", "Create") : !await Can("Warehouse", "Edit", model.Id)) return Forbid();
        if (model == null) return BadRequest();
        if (access.IsEnforced("Warehouse"))
        {
            model.UserIds = (model.UserIds ?? []).Distinct().ToList();
            if (model.UserIds.Count != await userManager.Users.CountAsync(u => model.UserIds.Contains(u.Id) && u.IsEmployee, Ct))
                return BadRequest("کاربران انبار باید از کارکنان معتبر انتخاب شوند.");
        }
        if (model.IsMain && !(await Has("Warehouse", "ManageSystem"))) return Forbid();

        Warehouse warehouse = null;
        if (model.Id != Guid.Empty) {
            warehouse = await warehouseRepository.FindAsync(model.Id, HttpContext.RequestAborted);
            if (warehouse == null) return NotFound();
            if (!warehouse.CanManage((await Has("Warehouse", "ManageSystem")))) return Forbid();
            if (access.IsEnforced("Warehouse") && !await Can("Warehouse", "ManageUsers", warehouse.Id) &&
                !(warehouse.WarehouseUsers ?? []).Select(u => u.UserId).ToHashSet().SetEquals(model.UserIds ?? [])) return Forbid();
        }

        if (access.IsEnforced("Warehouse") && model.Id == Guid.Empty && (model.UserIds?.Count ?? 0) > 0 && !await Has("Warehouse", "ManageUsers")) return Forbid();
        var user = await userManager.GetUserAsync(HttpContext.User);
        if (user == null) return Unauthorized();

        if (model.Id == Guid.Empty)
        {
            warehouse = new Warehouse {
                Title = model.Title,
                IsMain = model.IsMain,
                UserCreator = user.FullName,
                UserCreatorID = user.Id,
                WarehouseUsers = model.UserIds?.ConvertAll(userId => new WarehouseUser { UserId = userId })
            };

            warehouseRepository.Add(warehouse);
            await logSystemService.LogChange(warehouse, null, LogActionEnum.ثبت, user);
        } else
        {
            warehouse.IsMain = model.IsMain;
            warehouse.Title = model.Title;
            warehouse.ModifyDate = DateTime.Now;
            warehouse.ModifyDateTxt = BaseServices.GetDateTimePersian();
            warehouse.UserModify = user.FullName;
            warehouse.UserModifyID = user.Id;

            if (access.IsEnforced("Warehouse"))
            {
                var requested = (model.UserIds ?? []).ToHashSet();
                foreach (var existing in warehouse.WarehouseUsers.Where(u => !requested.Contains(u.UserId)).ToList())
                    warehouse.WarehouseUsers.Remove(existing);
                var existingIds = warehouse.WarehouseUsers.Select(u => u.UserId).ToHashSet();
                foreach (var userId in requested.Where(id => !existingIds.Contains(id)))
                    warehouse.WarehouseUsers.Add(new WarehouseUser { WarehouseId = warehouse.Id, UserId = userId });
            }
            else warehouse.WarehouseUsers = model.UserIds?.ConvertAll(userId => new WarehouseUser { WarehouseId = warehouse.Id, UserId = userId });

            var oldWarehouse = await db.Warehouses.AsNoTracking().Include(w => w.WarehouseUsers).FirstOrDefaultAsync(x => x.Id == model.Id);
            await logSystemService.LogChange(oldWarehouse, warehouse, LogActionEnum.ویرایش, user, ["WarehouseUsers"]);
        }

        await warehouseRepository.SaveChangesAsync(HttpContext.RequestAborted);
        return Ok();
    }


    public async Task<IActionResult> GetWarehouse(Guid id)
    {
        if (!await Can("Warehouse", "View", id)) return Forbid();
        try
        {
            var item = await db.Warehouses.AsNoTracking()
                .Include(f => f.WarehouseUsers)
                .Select(f => new WarehouseVModel {
                    Id = f.Id,
                    Title = f.Title,
                    IsMain = f.IsMain,
                    UserIds = f.WarehouseUsers.Select(f => f.UserId).ToList()
                })
                .FirstOrDefaultAsync(f => f.Id == id);

            if (item == null) return NotFound("رکوردی یافت نشد!");

            return Ok(new { item.Id, item.Title, item.IsMain, item.UserIds, canManageUsers = await Can("Warehouse", "ManageUsers", item.Id) });
        }
        catch (Exception)
        {
            return BadRequest();
        }
    }


    [HttpDelete]
    public async Task<IActionResult> DeleteWarehouse(Guid id)
    {
        if (!await Can("Warehouse", "Delete", id)) return Forbid();
        if (access.IsEnforced("Warehouse") && (await db.WarehouseProducts.AnyAsync(p => p.WarehouseId == id, Ct) || await db.WarehouseVouchers.AnyAsync(v => v.WarehouseId == id, Ct))) return Conflict("انبار دارای کالا یا حواله است.");
        if (id == Guid.Empty) return BadRequest();

        var warehouse = await warehouseRepository.FindAsync(id, HttpContext.RequestAborted);
        if (warehouse == null) return NotFound("رکوردی یافت نشد!");

        if (!warehouse.CanManage((await Has("Warehouse", "ManageSystem")))) return Forbid();

        var user = await userManager.GetUserAsync(HttpContext.User);

        warehouse.IsDeleted = true;
        warehouse.UserModifyID = user.Id;
        warehouse.UserModify = user.FullName;
        warehouse.ModifyDate = DateTime.Now;
        warehouse.ModifyDateTxt = BaseServices.GetDateTimePersian();

        await logSystemService.LogChange(warehouse, null, LogActionEnum.حذف, user);
        await warehouseRepository.SaveChangesAsync(HttpContext.RequestAborted);
        return Ok();
    }


    /*--------------------------------- warehouseProduct ----------------------------------*/

    public async Task<IActionResult> GetWarehouseProduct(Guid id)
    {
        if (!await Can("WarehouseProduct", "View", id)) return Forbid();
        try
        {
            var item = await db.WarehouseProducts.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);
            if (item == null) return NotFound();

            return Ok(item);
        }
        catch (Exception)
        {
            return BadRequest();
        }
    }


    [HttpPost]
    public async Task<IActionResult> GetWarehouseProductByFilteredIds([FromBody] GetAllBySelectedVModel model)
    {
        if (model?.FilterIds == null) return BadRequest();
        if (!await access.HasCapabilityAsync("WarehouseVoucher", "Create", Ct)) return Forbid();
        var ids = model.FilterIds.Distinct().ToArray();
        if (ids.Length == 0) return BadRequest();
        var products = await access.ApplyAsync(db.WarehouseProducts.AsNoTracking().Where(product => ids.Contains(product.Id)), "View", Ct);
        var destinations = await products.GroupBy(product => product.WarehouseId)
            .Select(group => new { WarehouseId = group.Key, Count = group.Count() }).ToListAsync(Ct);
        if (destinations.Count != 1 || destinations[0].Count != ids.Length ||
            !await access.CanCreateAsync(ProposedVoucher(destinations[0].WarehouseId, ids), Ct)) return Forbid();
        try
        {
            var data = await products
                .Select(f => new {
                    WarehouseProductId = f.Id,
                    f.ProductDescription,
                    f.ProductSmallName,
                    f.UnitTxt,
                    WStock = f.Transactions.Sum(t => t.TransactionType == WarehouseTransactionTypeEnum.ورود ? t.Weight : -t.Weight),
                    InCirculation = f.WarehouseProductVouchers.Where(v => v.WarehouseVoucher.Status != WarehouseVoucherStatusEnum.تحویل_شده)
                        .Sum(v => v.Weight)
                })
                .Select(x => new {
                    x.WarehouseProductId,
                    x.ProductDescription,
                    x.ProductSmallName,
                    x.UnitTxt,
                    Stock = x.WStock - x.InCirculation
                })
                .ToListAsync();
            return Ok(data);
        }
        catch (Exception)
        {
            return BadRequest();
        }
    }

    [HttpPost]
    public async Task<IActionResult> GetWarehouseProductsDt(Guid warehouseId)
    {
        if (!await Can("Warehouse", "View", warehouseId) || !await access.HasViewAsync("WarehouseProduct", Ct)) return Forbid();
        if (warehouseId == Guid.Empty) return BadRequest();
        try
        {
            var draw = Request.Form["draw"].FirstOrDefault();
            var start = Convert.ToInt32(Request.Form["start"].FirstOrDefault() ?? "0");
            var length = Convert.ToInt32(Request.Form["length"].FirstOrDefault() ?? "10");
            var searchValue = Request.Form["search[value]"].FirstOrDefault();
            var sortColumnIndex = Request.Form["order[0][column]"].FirstOrDefault();
            var sortDirection = Request.Form["order[0][dir]"].FirstOrDefault();
            var sortColumn = Request.Form[$"columns[{sortColumnIndex}][data]"].FirstOrDefault();
//        var model = JsonConvert.DeserializeObject<FilterVModel>(Request.Form["model"].FirstOrDefault());

            var query = (await access.ApplyAsync(db.WarehouseProducts.AsNoTracking(), "View", Ct))
                .Where(f => f.WarehouseId == warehouseId)
                .AsQueryable();

            if (!string.IsNullOrEmpty(searchValue))
            {
                var serVal = searchValue.Trim();
                query = query.Where(f =>
                    f.ProductDescription.Contains(serVal) ||
                    f.ProductSmallName.Contains(serVal) ||
                    f.UserCreator.Contains(serVal)
                );
            }

            if (!string.IsNullOrEmpty(sortColumn) && !string.IsNullOrEmpty(sortDirection))
            {
                var isAsc = sortDirection == "asc";

                query = sortColumn switch {
                    "productSmallName" => isAsc ? query.OrderBy(c => c.ProductSmallName) : query.OrderByDescending(c => c.ProductSmallName),
                    "productDescription" => isAsc ? query.OrderBy(c => c.ProductDescription) : query.OrderByDescending(c => c.ProductDescription),
                    _ => isAsc ? query.OrderBy(c => c.CreateDate) : query.OrderByDescending(c => c.CreateDate),
                };
            } else
            {
                query = query.OrderByDescending(c => c.CreateDate);
            }

            var recordsTotal = await query.CountAsync();

            if (length != -1)
            {
                query = query.Skip(start).Take(length);
            }

            var data = await query
                .Select(x => new {
                    WarehouseProductId = x.Id,
                    x.ProductDescription,
                    x.ProductSmallName,
                    x.UnitTxt,
                    x.Id,
                    x.ProductCode,
                    x.Unit,
                    x.UserCreator,
                    WStock = x.Transactions.Sum(t => t.TransactionType == WarehouseTransactionTypeEnum.ورود ? t.Weight : -t.Weight),
                    InCirculation = x.WarehouseProductVouchers.Where(v => v.WarehouseVoucher.Status != WarehouseVoucherStatusEnum.تحویل_شده)
                        .Sum(v => v.Weight)
                })
                .Select(x => new {
                    x.Id,
                    x.ProductCode,
                    x.ProductSmallName,
                    x.ProductDescription,
                    x.Unit,
                    x.UnitTxt,
                    x.UserCreator,
                    Stock = x.WStock - x.InCirculation
                })
                .ToListAsync();

            var candidate = data.FirstOrDefault(row => row.Stock > 0);
            var canIssue = candidate != null && await access.CanCreateAsync(ProposedVoucher(warehouseId, [candidate.Id]), Ct);
            var canReceive = await access.HasCapabilityAsync("WarehouseTransaction", "Create", Ct) &&
                await access.CanWarehouseScopeAsync("WarehouseTransaction", "View", warehouseId, Ct);
            var canCreateProduct = canReceive && await Has("Product", "View") &&
                await access.CanCreateAsync(new WarehouseProduct { WarehouseId = warehouseId, UserCreatorID = userManager.GetUserId(User) }, Ct);
            var permissions = new {
                canEdit = await access.CanWarehouseScopeAsync("WarehouseProduct", "Edit", warehouseId, Ct),
                canDelete = await access.CanWarehouseScopeAsync("WarehouseProduct", "Delete", warehouseId, Ct),
                canHistory = await access.CanWarehouseScopeAsync("WarehouseTransaction", "View", warehouseId, Ct),
                canReceive,
                canCreateProduct,
                canIssue
            };
            return Json(new { draw, recordsTotal, recordsFiltered = recordsTotal, data = CapabilityRows.Attach(data, _ => permissions), capabilities = permissions });
        }
        catch (Exception e)
        {
            return BadRequest();
        }
    }


    [HttpPost]
    public async Task<IActionResult> UpdateWarehouseProduct([FromBody] WarehouseProduct model)
    {
        if (model == null) return BadRequest();
        if (!await Can("WarehouseProduct", "Edit", model.Id) || !await Can("Warehouse", "View", model.WarehouseId)) return Forbid();
        if (model == null) return BadRequest();
        if (await IsManualWriteBlockedAsync(model.WarehouseId, [model.Id]))
            return BadRequest(SystemWarehouseMessage);

        if (model == null) return BadRequest();
        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            var user = await userManager.GetUserAsync(HttpContext.User);

            model.UnitTxt = model.Unit.ToString().Replace("_", " ");

            model.ModifyDate = DateTime.Now;
            model.ModifyDateTxt = BaseServices.GetDateTimePersian();
            model.UserModify = user.FullName;
            model.UserModifyID = user.Id;


            var oldData = await db.WarehouseProducts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == model.Id);
            if (oldData == null) return NotFound();
            if (access.IsEnforced("Product") && oldData.ProductCode != model.ProductCode)
            {
                if (!await Has("Product", "View")) return Forbid();
                var catalogProduct = await db.Products.AsNoTracking()
                    .Where(product => product.Id == model.ProductCode && !product.IsDeleted)
                    .Select(product => new { product.Title }).SingleOrDefaultAsync(Ct);
                if (catalogProduct == null) return BadRequest("کالای انتخاب‌شده معتبر نیست.");
                model.ProductSmallName = catalogProduct.Title;
            }
            else if (access.IsEnforced("Product"))
                model.ProductSmallName = oldData.ProductSmallName;
            if (oldData?.SupplyFactorItemId != null || oldData?.FactorItemId != null)
                return BadRequest("محصول مرتبط با تخصیص فقط از فاکتور مربوط قابل ویرایش است.");
            if (access.IsEnforced("WarehouseProduct"))
            {
                if (model.WarehouseId != oldData.WarehouseId) return BadRequest("تغییر انبار کالا مجاز نیست.");
                model.UserCreatorID = oldData.UserCreatorID;
                model.UserCreator = oldData.UserCreator;
                model.CreateDate = oldData.CreateDate;
                model.CreateDateTxt = oldData.CreateDateTxt;
                model.IsDeleted = oldData.IsDeleted;
                model.FactorItemId = oldData.FactorItemId;
                model.SupplyFactorItemId = oldData.SupplyFactorItemId;
                model.Warehouse = null;
                model.Product = null;
                model.FactorItem = null;
                model.SupplyFactorItem = null;
                model.Transactions = null;
                model.WarehouseProductVouchers = null;
            }
            await logSystemService.LogChange(oldData, model, LogActionEnum.ویرایش, user);


            db.WarehouseProducts.Update(model);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Ok(model);
        }
        catch (Exception)
        {
            await transaction.RollbackAsync();
            return BadRequest();
        }
    }


    [HttpDelete]
    public async Task<IActionResult> DeleteWarehouseProduct(Guid id)
    {
        if (!await Can("WarehouseProduct", "Delete", id)) return Forbid();
        if (await IsManualWriteBlockedAsync(productIds: [id]))
            return BadRequest(SystemWarehouseMessage);

        if (id == Guid.Empty) return BadRequest();

        var warehouseProduct = await db.WarehouseProducts.FindAsync(id);
        if (warehouseProduct == null) return NotFound("رکوردی یافت نشد!");
        if (warehouseProduct.SupplyFactorItemId != null || warehouseProduct.FactorItemId != null)
            return BadRequest("محصول مرتبط با تخصیص قابل حذف مستقیم نیست.");


        var hasVoucher = await db.WarehouseProductVouchers.AnyAsync(f => f.WarehouseProductId == id);
        if (hasVoucher) return BadRequest("این محصول دارای حواله انبار است و امکان حذف آن وجود ندارد.");

        var stock = await db.WarehouseTransactions.GetStockAsync(warehouseProduct.Id);
        if (stock > 0) return BadRequest("این محصول دارای موجودی است و امکان حذف آن وجود ندارد.");


        var user = await userManager.GetUserAsync(HttpContext.User);

        warehouseProduct.IsDeleted = true;

        warehouseProduct.UserModifyID = user.Id;
        warehouseProduct.UserModify = user.FullName;
        warehouseProduct.ModifyDate = DateTime.Now;
        warehouseProduct.ModifyDateTxt = BaseServices.GetDateTimePersian();

        await logSystemService.LogChange(warehouseProduct, null, LogActionEnum.حذف, user);
        await db.SaveChangesAsync();

        return Ok();
    }


    /*--------------------------------- warehouseTransaction ----------------------------------*/

    public async Task<IActionResult> GetWarehouseTransaction(Guid id)
    {
        if (!await Can("WarehouseTransaction", "View", id)) return Forbid();
        try
        {
            var item = await db.WarehouseTransactions.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);
            if (item == null) return NotFound();

            return Ok(item);
        }
        catch (Exception)
        {
            return BadRequest();
        }
    }

    [HttpPost]
    public async Task<IActionResult> GetWarehouseTransactionsDt(Guid productId)
    {
        if (!await Can("WarehouseProduct", "View", productId) || !await access.HasViewAsync("WarehouseTransaction", Ct)) return Forbid();
        var draw = Request.Form["draw"].FirstOrDefault();
        var start = Convert.ToInt32(Request.Form["start"].FirstOrDefault() ?? "0");
        var length = Convert.ToInt32(Request.Form["length"].FirstOrDefault() ?? "10");
        var searchValue = Request.Form["search[value]"].FirstOrDefault();
        var sortColumnIndex = Request.Form["order[0][column]"].FirstOrDefault();
        var sortDirection = Request.Form["order[0][dir]"].FirstOrDefault();
        var sortColumn = Request.Form[$"columns[{sortColumnIndex}][data]"].FirstOrDefault();

        var query = (await access.ApplyAsync(db.WarehouseTransactions.AsNoTracking(), "View", Ct))
            .Where(f => f.WarehouseProductId == productId)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchValue))
        {
            var serVal = searchValue.Trim();
            /*query = query.Where(f =>
                f.ProductTxt.Contains(serVal)
            );*/
        }

        if (!string.IsNullOrEmpty(sortColumn) && !string.IsNullOrEmpty(sortDirection))
        {
            var isAsc = sortDirection == "asc";

            query = sortColumn switch {
                "weight" => isAsc ? query.OrderBy(c => c.Weight) : query.OrderByDescending(c => c.Weight),
                "transactionType" => isAsc ? query.OrderBy(c => c.TransactionType) : query.OrderByDescending(c => c.TransactionType),
                "userCreator" => isAsc ? query.OrderBy(c => c.UserCreator) : query.OrderByDescending(c => c.UserCreator),
                _ => isAsc ? query.OrderBy(c => c.CreateDate) : query.OrderByDescending(c => c.CreateDate),
            };
        } else
        {
            query = query.OrderByDescending(c => c.CreateDate);
        }

        var recordsTotal = await query.CountAsync();

        if (length != -1)
        {
            query = query.Skip(start).Take(length);
        }

        var data = await query.ToListAsync(Ct);
        var permissions = new Dictionary<Guid, object>();
        var pageIds = data.Select(row => row.Id).ToArray();
        var pageRows = db.WarehouseTransactions.AsNoTracking().Where(row => pageIds.Contains(row.Id));
        var editableRows = await access.ApplyAsync(pageRows, "Edit", Ct);
        var deletableRows = await access.ApplyAsync(pageRows, "Delete", Ct);
        var editableIds = (await editableRows.Select(row => row.Id).ToListAsync(Ct)).ToHashSet();
        var deletableIds = (await deletableRows.Select(row => row.Id).ToListAsync(Ct)).ToHashSet();
        foreach (var row in data)
        {
            var manual = !row.FactorItemId.HasValue && !row.SupplyFactorItemId.HasValue && !row.WarehouseVoucherId.HasValue;
            permissions[row.Id] = new {
                canEdit = manual && editableIds.Contains(row.Id),
                canDelete = manual && deletableIds.Contains(row.Id)
            };
        }
        return Json(new { draw, recordsTotal, recordsFiltered = recordsTotal, data = CapabilityRows.Attach(data, row => permissions.GetValueOrDefault(row.Id)) });
    }

    private async Task<bool> AddTransaction(WarehouseTransactionVModel model, AppUser user)
    {
        if (await IsManualWriteBlockedAsync(model.WarehouseId,
                model.WarehouseProductId.HasValue ? [model.WarehouseProductId.Value] : [], model.WarehouseVoucherId))
            throw new InvalidOperationException(SystemWarehouseMessage);

        if (!SupplyAllocationRules.IsValidWeight(model.Weight))
            throw new ArgumentException("مقدار باید مثبت و حداکثر دارای چهار رقم اعشار باشد.");

        var warehouseProduct = await GetOrCreateWarehouseProduct(model, user);
        if (warehouseProduct == null) return false;
        if (!(await Has("Warehouse", "ManageSystem")) && warehouseProduct.WarehouseId == SupplyAllocationRules.CirculationId)
            throw new InvalidOperationException("گردش این انبار به‌صورت خودکار از فاکتور تامین ثبت می‌شود.");

        var warehouseTransaction = new WarehouseTransaction {
            WarehouseProductId = warehouseProduct.Id,
            WarehouseVoucherId = model.WarehouseVoucherId,
            Weight = model.Weight,
            TransactionType = model.TransactionType,
            UserCreator = user.FullName,
            UserCreatorID = user.Id
        };

        if (!await access.CanCreateAsync(warehouseTransaction, Ct)) return false;
        if (model.TransactionType == WarehouseTransactionTypeEnum.خروج && !model.WarehouseVoucherId.HasValue)
            await ValidateStock(warehouseProduct, model.Weight);

        db.WarehouseTransactions.Add(warehouseTransaction);
        await logSystemService.LogChange(warehouseTransaction, null, LogActionEnum.ثبت, user);
        return true;
    }

    private async Task<WarehouseProduct> GetOrCreateWarehouseProduct(WarehouseTransactionVModel model, AppUser user)
    {
        if (model.WarehouseProductId.HasValue)
        {
            return await db.WarehouseProducts.AsNoTracking().FirstOrDefaultAsync(
                product => product.Id == model.WarehouseProductId.Value && product.WarehouseId == model.WarehouseId, Ct);
        }

        if (access.IsEnforced("Product"))
        {
            var catalogProduct = await db.Products.AsNoTracking()
                .Where(product => product.Id == model.ProductCode && !product.IsDeleted)
                .Select(product => new { product.Title }).SingleOrDefaultAsync(Ct);
            if (catalogProduct == null) throw new ArgumentException("کالای انتخاب‌شده معتبر نیست.");
            model.ProductSmallName = catalogProduct.Title;
        }

        var exists = await db.WarehouseProducts.AnyAsync(x =>
            x.WarehouseId == model.WarehouseId &&
            x.ProductCode == model.ProductCode &&
            x.ProductDescription == model.ProductDescription);

        if (exists)
            throw new InvalidOperationException("این محصول قبلاً در این انبار ثبت شده است.");

        var newWarehouseProduct = new WarehouseProduct {
            WarehouseId = model.WarehouseId,
            ProductCode = model.ProductCode,
            ProductSmallName = model.ProductSmallName,
            ProductDescription = model.ProductDescription,
            Unit = model.Unit,
            UnitTxt = model.Unit.ToString().Replace("_", " "),
            UserCreator = user.FullName,
            UserCreatorID = user.Id
        };

        if (!await access.CanCreateAsync(newWarehouseProduct, Ct)) return null;

        db.WarehouseProducts.Add(newWarehouseProduct);
        await logSystemService.LogChange(newWarehouseProduct, null, LogActionEnum.ثبت, user);
        // Keep the new product inside the stock transaction so the movement can check its real linked record.
        await db.SaveChangesAsync(Ct);

        return newWarehouseProduct;
    }

    private async Task ValidateStock(WarehouseProduct warehouseProduct, decimal weight, Guid? excludedVoucherId = null)
    {
        var availableStock = await db.GetWarehouseProductAvailableStockAsync(warehouseProduct.Id, excludedVoucherId: excludedVoucherId);

        if (weight > availableStock)
        {
            throw new InvalidOperationException(
                $"موجودی ({warehouseProduct.ProductSmallName} {warehouseProduct.ProductDescription}) کافی نیست. \n" +
                $"موجودی فعلی: {availableStock} {warehouseProduct.UnitTxt}");
        }
    }

    [HttpPost]
    public async Task<IActionResult> AddWarehouseTransaction([FromBody] WarehouseTransactionVModel model)
    {
        if (model == null || model.Id != Guid.Empty || model.WarehouseVoucherId.HasValue ||
            !Enum.IsDefined(model.TransactionType)) return BadRequest();

        if (!await access.HasCapabilityAsync("WarehouseTransaction", "Create", Ct)) return Forbid();
        if (!model.WarehouseProductId.HasValue &&
            (model.TransactionType != WarehouseTransactionTypeEnum.ورود ||
             !await Has("Product", "View") ||
             !await access.HasCapabilityAsync("WarehouseProduct", "Create", Ct))) return Forbid();

        var user = await userManager.GetUserAsync(User);
        if (user == null) return Forbid();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, Ct);
        try
        {
            if (!await AddTransaction(model, user) || !await access.IsWriteAuthorityCurrentAsync(Ct)) return Forbid();
            await db.SaveChangesAsync(Ct);
            await transaction.CommitAsync(Ct);
            return Ok();
        }
        catch (ArgumentException ex)
        {
            await transaction.RollbackAsync();
            return BadRequest(ex.Message);
        }
        catch (KeyNotFoundException ex)
        {
            await transaction.RollbackAsync();
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            await transaction.RollbackAsync();
            return Conflict(ex.Message);
        }
        catch (Exception)
        {
            return BadRequest();
        }
    }

    [HttpPost]
    public async Task<IActionResult> UpdateWarehouseTransaction([FromBody] WarehouseTransaction model)
    {
        if (model == null) return BadRequest();
        if (!await Can("WarehouseTransaction", "Edit", model.Id)) return Forbid();
        if (model == null) return BadRequest();
        if (await IsManualWriteBlockedAsync(productIds: [model.WarehouseProductId],
                voucherId: model.WarehouseVoucherId, transactionId: model.Id))
            return BadRequest(SystemWarehouseMessage);

        if (model == null) return BadRequest();
        if (!SupplyAllocationRules.IsValidWeight(model.Weight)) return BadRequest("مقدار باید مثبت و حداکثر دارای چهار رقم اعشار باشد.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            var data = await db.WarehouseTransactions.FirstOrDefaultAsync(x => x.Id == model.Id);
            if (data == null) return NotFound();
            if (access.IsEnforced("WarehouseTransaction") && (data.WarehouseVoucherId.HasValue || model.WarehouseProductId != data.WarehouseProductId || model.TransactionType != data.TransactionType || model.WarehouseVoucherId != data.WarehouseVoucherId)) return BadRequest("تغییر نوع، کالا یا حواله تراکنش مجاز نیست.");
            if (data.SupplyFactorItemId != null || data.FactorItemId != null)
                return BadRequest("تراکنش خودکار تخصیص فقط از فاکتور مربوط قابل اصلاح است.");

            var user = await userManager.GetUserAsync(HttpContext.User);

            // موجودی فعلی بدون این تراکنش

            var availableStockWithoutCurrent =
                await db.GetWarehouseProductAvailableStockAsync(data.WarehouseProductId, excludedTransactionId: data.Id);
            var newStock = availableStockWithoutCurrent + (model.TransactionType == WarehouseTransactionTypeEnum.ورود ? model.Weight : -model.Weight);

            if (newStock < 0) return BadRequest("ویرایش این تراکنش موجب منفی شدن موجودی می‌شود و امکان‌پذیر نیست.");

            data.Weight = model.Weight;

            data.ModifyDate = DateTime.Now;
            data.ModifyDateTxt = BaseServices.GetDateTimePersian();
            data.UserModify = user.FullName;
            data.UserModifyID = user.Id;

            var oldData = (WarehouseTransaction)db.Entry(data).OriginalValues.ToObject();
            await logSystemService.LogChange(oldData, data, LogActionEnum.ویرایش, user);

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Ok(new { stock = newStock });
        }
        catch (Exception)
        {
            await transaction.RollbackAsync();
            return BadRequest();
        }
    }


    [HttpDelete]
    public async Task<IActionResult> DeleteWarehouseTransaction(Guid id)
    {
        if (!await Can("WarehouseTransaction", "Delete", id)) return Forbid();
        if (await IsManualWriteBlockedAsync(transactionId: id))
            return BadRequest(SystemWarehouseMessage);

        if (id == Guid.Empty) return BadRequest();

        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            var warehouseTransaction = await db.WarehouseTransactions.FirstOrDefaultAsync(x => x.Id == id);

            if (warehouseTransaction == null)
                return NotFound("رکوردی یافت نشد!");
            if (access.IsEnforced("WarehouseTransaction") && warehouseTransaction.WarehouseVoucherId.HasValue) return BadRequest("تراکنش حواله قابل حذف مستقل نیست.");
            if (warehouseTransaction.SupplyFactorItemId != null || warehouseTransaction.FactorItemId != null)
                return BadRequest("تراکنش خودکار تخصیص قابل حذف مستقیم نیست.");

            var availableStock = await db.GetWarehouseProductAvailableStockAsync(warehouseTransaction.WarehouseProductId,
                excludedTransactionId: warehouseTransaction.Id);

            if (availableStock < 0)
                return BadRequest("حذف این تراکنش موجب منفی شدن موجودی می‌شود و امکان‌پذیر نیست.");

            var user = await userManager.GetUserAsync(HttpContext.User);

            warehouseTransaction.IsDeleted = true;

            warehouseTransaction.UserModifyID = user.Id;
            warehouseTransaction.UserModify = user.FullName;
            warehouseTransaction.ModifyDate = DateTime.Now;
            warehouseTransaction.ModifyDateTxt = BaseServices.GetDateTimePersian();

            await logSystemService.LogChange(warehouseTransaction, null, LogActionEnum.حذف, user);

            await db.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new { stock = availableStock });
        }
        catch (Exception)
        {
            await transaction.RollbackAsync();
            return BadRequest();
        }
    }


    /*--------------------------------- warehouseVoucher ----------------------------------*/

    public async Task<IActionResult> Voucher(Guid? warehouseId = null)
    {
        if (!await access.HasViewAsync("WarehouseVoucher", Ct) || (warehouseId.HasValue && !await Can("Warehouse", "View", warehouseId.Value))) return Forbid();
        var data = await GetWarehouseVouchersAsync(model: new WarehouseVoucherListVModel(), warehouseId: warehouseId);
        return View(data);
    }

    [HttpPost]
    public async Task<IActionResult> GetWarehouseVouchers([FromBody] WarehouseVoucherListVModel model, [FromQuery] Guid? warehouseId = null)
    {
        if (!await access.HasViewAsync("WarehouseVoucher", Ct) || (warehouseId.HasValue && !await Can("Warehouse", "View", warehouseId.Value))) return Forbid();
        var data = await GetWarehouseVouchersAsync(model, warehouseId: warehouseId);

        var html = await vrs.RenderToStringAsync("_WarehouseVouchers", data);
        return Ok(new { data.DisplayFrom, data.DisplayTo, data.TotalCount, html });
    }

    [HttpGet]
    public async Task<IActionResult> GetLastWarehouseVouchers(Guid warehouseId)
    {
        if (!await access.HasViewAsync("WarehouseVoucher", Ct) || !await Can("Warehouse", "View", warehouseId)) return Forbid();
        var model = new WarehouseVoucherListVModel {
            Page = 1,
            PageSize = 6,
        };

        var data = await GetWarehouseVouchersAsync(model, warehouseId: warehouseId);
        return PartialView("_WarehouseVouchersGrid", data.Items);
    }


    private async Task<WarehouseVoucherListVModel> GetWarehouseVouchersAsync(WarehouseVoucherListVModel model, Guid? warehouseId = null)
    {
        var query = (await access.ApplyAsync(db.WarehouseVouchers.AsNoTracking(), "View", Ct))
            .Include(x => x.Warehouse)
            .Include(x => x.WarehouseProductVouchers)
            .ThenInclude(x => x.WarehouseProduct)
            .AsQueryable();

        var isManager = await access.HasAnyAsync("Warehouse", "ManageUsers", Ct) || await access.HasAnyAsync("Warehouse", "Edit", Ct) || await access.HasAnyAsync("Warehouse", "Delete", Ct) || await Has("Warehouse", "Create");


        var warehouses = await query
            .Select(x => new WarehouseVModel {
                Id = x.Warehouse.Id,
                Title = x.Warehouse.Title
            })
            .Distinct()
            .OrderBy(x => x.Title)
            .ToListAsync();


        if (warehouseId.HasValue)
        {
            query = query.Where(x => x.WarehouseId == warehouseId);
        }

        if (model.Status.HasValue)
        {
            query = query.Where(x => x.Status == model.Status);
        }

        if (!string.IsNullOrWhiteSpace(model.Search))
        {
            var search = model.Search.Trim();

            var isVoucherNumber = int.TryParse(search, out var voucherNumber);

            query = query.Where(x =>
                (isVoucherNumber && x.VoucherNumber == voucherNumber) ||
                x.UserCreator.Contains(search) ||
                x.WarehouseProductVouchers.Any(p =>
                    p.WarehouseProduct.ProductSmallName.Contains(search) ||
                    p.WarehouseProduct.ProductDescription.Contains(search)
                )
            );
        }

        var totalCount = await query.CountAsync();

        var page = Math.Max(model.Page, 1);

        var items = await query
            .OrderByDescending(x => x.CreateDate)
            .Skip((page - 1) * model.PageSize)
            .Take(model.PageSize)
            .ToListAsync();


        return new WarehouseVoucherListVModel {
            Items = items,
            Page = page,
            PageSize = model.PageSize,
            TotalCount = totalCount,
            Warehouses = warehouses,
        };
    }

    [HttpGet]
    public async Task<IActionResult> GetWarehouseVoucher(Guid id)
    {
        if (!await CanVoucherAction(id, "View")) return Forbid();
        if (id == Guid.Empty) return BadRequest();

        var warehouseProductVouchers = await db.WarehouseProductVouchers
            .AsNoTracking()
            .Where(x => x.WarehouseVoucherId == id)
            .Select(v => new {
                v.WarehouseProductId,
                v.Weight,
                v.WarehouseProduct.ProductSmallName,
                v.WarehouseProduct.ProductDescription,
                v.WarehouseProduct.UnitTxt,
                WStock = v.WarehouseProduct.Transactions.Sum(t => t.TransactionType == WarehouseTransactionTypeEnum.ورود ? t.Weight : -t.Weight),
                InCirculation = v.WarehouseProduct.WarehouseProductVouchers
                    .Where(x => x.WarehouseVoucher.Status != WarehouseVoucherStatusEnum.تحویل_شده && x.WarehouseVoucherId != id)
                    .Sum(x => x.Weight)
            })
            .Select(v => new {
                v.WarehouseProductId,
                v.Weight,
                v.ProductSmallName,
                v.ProductDescription,
                v.UnitTxt,
                Stock = v.WStock - v.InCirculation
            })
            .ToListAsync();

        return Ok(warehouseProductVouchers);
    }

    public async Task<IActionResult> VoucherDetail(Guid id)
    {
        if (!await CanVoucherAction(id, "View")) return Forbid();
        if (id == Guid.Empty) return BadRequest();

        var voucher = await db.WarehouseVouchers
            .Include(x => x.Warehouse)
            .Include(x => x.WarehouseProductVouchers)
            .ThenInclude(x => x.WarehouseProduct)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (voucher == null) return NotFound();

        return View(voucher);
    }

    private WarehouseVoucher ProposedVoucher(Guid warehouseId, IEnumerable<Guid> productIds) => new()
    {
        WarehouseId = warehouseId,
        UserCreatorID = userManager.GetUserId(User),
        Status = WarehouseVoucherStatusEnum.در_انتظار_تایید_تامین,
        WarehouseProductVouchers = productIds.Select(id => new WarehouseProductVoucher { WarehouseProductId = id }).ToList()
    };

    [HttpPost]
    public async Task<IActionResult> AddWarehouseVoucher([FromBody] WarehouseVoucher model)
    {
        if (model == null) return BadRequest();
        if (!await access.HasCapabilityAsync("WarehouseVoucher", "Create", Ct)) return Forbid();
        if (model.Id != Guid.Empty) return BadRequest();
        if (model.WarehouseProductVouchers == null || model.WarehouseProductVouchers.Count == 0)
            return BadRequest("حداقل یک محصول باید در حواله وجود داشته باشد.");
        if (model.WarehouseProductVouchers.Any(product => !SupplyAllocationRules.IsValidWeight(product.Weight)))
            return BadRequest("مقدار باید بیشتر از صفر باشد.");

        var weights = model.WarehouseProductVouchers.ToLookup(product => product.WarehouseProductId, product => product.Weight);
        if (weights.Count != model.WarehouseProductVouchers.Count)
            return BadRequest("کالای تکراری در حواله مجاز نیست.");

        var user = await userManager.GetUserAsync(User);
        if (user == null) return Forbid();
        var ids = weights.Select(group => group.Key).ToArray();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, Ct);
        try
        {
            var productsQuery = await access.ApplyAsync(db.WarehouseProducts.AsNoTracking().Where(product => ids.Contains(product.Id)), "View", Ct);
            var products = await productsQuery.ToListAsync(Ct);
            if (products.Count != ids.Length) return Forbid();

            var warehouses = products.Select(product => product.WarehouseId).Distinct().ToArray();
            if (warehouses.Length != 1)
                return BadRequest("محصولات حواله باید متعلق به یک انبار باشند.");

            var warehouseId = warehouses[0];
            if (model.WarehouseId != Guid.Empty && model.WarehouseId != warehouseId) return BadRequest();

            model = ProposedVoucher(warehouseId, ids);
            model.UserCreator = user.FullName;
            foreach (var item in model.WarehouseProductVouchers) item.Weight = weights[item.WarehouseProductId].Single();
            if (!await access.CanCreateAsync(model, Ct)) return Forbid();

            if (await IsManualWriteBlockedAsync(warehouseId, ids))
                return BadRequest(SystemWarehouseMessage);
            if (warehouseId == SupplyAllocationRules.CirculationId && !await Has("Warehouse", "ManageSystem"))
                return BadRequest("خروج انبار گردشی از طریق تخصیص فاکتور تامین ثبت می‌شود.");

            foreach (var product in products) await ValidateStock(product, weights[product.Id].Single());

            if (!await access.IsWriteAuthorityCurrentAsync(Ct)) return Forbid();

            db.WarehouseVouchers.Add(model);
            await db.SaveChangesAsync();
            await logSystemService.LogChange(model, null, LogActionEnum.ثبت, user);

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            await transaction.RollbackAsync();
            return Conflict(ex.Message);
        }
        catch (Exception)
        {
            await transaction.RollbackAsync();
            return BadRequest();
        }
    }

    [HttpPost]
    public async Task<IActionResult> EditWarehouseVoucher([FromBody] WarehouseVoucher model)
    {
        if (model == null) return BadRequest();
        if (model.Id == Guid.Empty) return BadRequest();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, Ct);
        if (!await SqlTransactionLock.TryAcquireAsync(db, $"WarehouseVoucher:{model.Id:D}", Ct))
            return Conflict("عملیات دیگری روی این حواله در حال انجام است.");
        if (!await CanVoucherAction(model.Id, "Edit")) return Forbid();
        if (await IsManualWriteBlockedAsync(model.WarehouseId,
                model.WarehouseProductVouchers?.Select(p => p.WarehouseProductId).Distinct().ToArray() ?? [], model.Id))
            return BadRequest(SystemWarehouseMessage);

        if (model.WarehouseProductVouchers == null || model.WarehouseProductVouchers.Count == 0)
            return BadRequest("حداقل یک محصول باید در حواله وجود داشته باشد.");

        if (model.WarehouseProductVouchers.Any(x => !SupplyAllocationRules.IsValidWeight(x.Weight)))
            return BadRequest("مقدار باید مثبت و حداکثر دارای چهار رقم اعشار باشد.");

        var user = await userManager.GetUserAsync(HttpContext.User);

        if (user == null)
            return Unauthorized();

        var voucher = await db.WarehouseVouchers
            .Include(x => x.WarehouseProductVouchers)
            .Include(x => x.Transactions)
            .FirstOrDefaultAsync(x => x.Id == model.Id);

        if (voucher == null)
            return NotFound("حواله مورد نظر یافت نشد.");

        if (voucher.Status == WarehouseVoucherStatusEnum.تحویل_شده)
            return BadRequest("این حواله در وضعیت قابل ویرایش نیست.");
        if (access.IsEnforced("WarehouseVoucher"))
        {
            var ids = model.WarehouseProductVouchers.Select(p => p.WarehouseProductId).ToArray();
            if (ids.Distinct().Count() != ids.Length || (model.WarehouseId != Guid.Empty && model.WarehouseId != voucher.WarehouseId)) return BadRequest();
            if (!await CanVoucherProducts(voucher.WarehouseId, ids)) return Forbid();
            model.WarehouseProductVouchers = model.WarehouseProductVouchers.Select(p => new WarehouseProductVoucher {
                WarehouseVoucherId = voucher.Id, WarehouseProductId = p.WarehouseProductId, Weight = p.Weight
            }).ToList();
        }

        if (!await access.IsWriteAuthorityCurrentAsync(Ct)) return Forbid();
        try
        {
            foreach (var item in model.WarehouseProductVouchers)
            {
                var warehouseProduct = await db.WarehouseProducts.FirstOrDefaultAsync(x => x.Id == item.WarehouseProductId);

                if (warehouseProduct == null)
                    return NotFound("محصول مورد نظر یافت نشد.");

                if (!(await Has("Warehouse", "ManageSystem")) && warehouseProduct.WarehouseId == SupplyAllocationRules.CirculationId)
                    return BadRequest("خروج انبار گردشی از طریق تخصیص فاکتور تامین ثبت می‌شود.");
                await ValidateStock(warehouseProduct, item.Weight, voucher.Id);
            }

            if (access.IsEnforced("WarehouseVoucher"))
            {
                var requested = model.WarehouseProductVouchers.ToDictionary(p => p.WarehouseProductId, p => p.Weight);
                foreach (var existing in voucher.WarehouseProductVouchers.ToList())
                {
                    if (requested.Remove(existing.WarehouseProductId, out var weight)) existing.Weight = weight;
                    else voucher.WarehouseProductVouchers.Remove(existing);
                }
                foreach (var (productId, weight) in requested)
                    voucher.WarehouseProductVouchers.Add(new WarehouseProductVoucher { WarehouseVoucherId = voucher.Id, WarehouseProductId = productId, Weight = weight });
            }
            else voucher.WarehouseProductVouchers = model.WarehouseProductVouchers;

            voucher.UserModifyID = user.Id;
            voucher.UserModify = user.FullName;
            voucher.ModifyDate = DateTime.Now;
            voucher.ModifyDateTxt = BaseServices.GetDateTimePersian();

            var oldVoucher = (WarehouseVoucher)db.Entry(voucher).OriginalValues.ToObject();
            await logSystemService.LogChange(oldVoucher, voucher, LogActionEnum.ویرایش, user);

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Ok();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return BadRequest();
        }
    }


    [HttpPost]
    public async Task<IActionResult> ConfirmWarehouseVoucher(Guid id)
    {
        if (id == Guid.Empty) return BadRequest();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, Ct);
        if (!await SqlTransactionLock.TryAcquireAsync(db, $"WarehouseVoucher:{id:D}", Ct))
            return Conflict("عملیات دیگری روی این حواله در حال انجام است.");
        if (!await CanVoucherAction(id, "Approve")) return Forbid();
        if (await IsManualWriteBlockedAsync(voucherId: id))
            return BadRequest(SystemWarehouseMessage);

        var voucher = await db.WarehouseVouchers.FindAsync(id);
        if (voucher is null) return NotFound();

        var user = await userManager.GetUserAsync(HttpContext.User);

        if (voucher.Status != WarehouseVoucherStatusEnum.در_انتظار_تایید_تامین)
        {
            return BadRequest("این حواله در وضعیت قابل تایید قرار ندارد.");
        }

        if (!await access.IsWriteAuthorityCurrentAsync(Ct)) return Forbid();
        voucher.Status = WarehouseVoucherStatusEnum.در_انتظار_تحویل;

        voucher.UserModify = user.FullName;
        voucher.UserModifyID = user.Id;
        voucher.ModifyDate = DateTime.Now;
        voucher.ModifyDateTxt = BaseServices.GetDateTimePersian();

        var oldVoucher = (WarehouseVoucher)db.Entry(voucher).OriginalValues.ToObject();
        await logSystemService.LogChange(oldVoucher, voucher, LogActionEnum.تایید_و_تغییر_وضعیت, user);
        await db.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);
        return Ok();
    }

    [HttpPost]
    public async Task<IActionResult> DeliverWarehouseVoucher(Guid id)
    {
        if (id == Guid.Empty) return BadRequest();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, Ct);
        if (!await SqlTransactionLock.TryAcquireAsync(db, $"WarehouseVoucher:{id:D}", Ct))
            return Conflict("عملیات دیگری روی این حواله در حال انجام است.");
        if (!await CanVoucherAction(id, "Deliver") ||
            !await access.HasCapabilityAsync("WarehouseTransaction", "Create", Ct)) return Forbid();
        if (await IsManualWriteBlockedAsync(voucherId: id))
            return BadRequest(SystemWarehouseMessage);

        var voucher = await db.WarehouseVouchers
            .Include(x => x.WarehouseProductVouchers)
            .ThenInclude(x => x.WarehouseProduct)
            .FirstOrDefaultAsync(x => x.Id == id);

        if (voucher is null) return NotFound();

        var user = await userManager.GetUserAsync(User);
        if (user == null) return Forbid();

        if (voucher.Status != WarehouseVoucherStatusEnum.در_انتظار_تحویل)
        {
            return BadRequest("این حواله در وضعیت قابل تحویل قرار ندارد.");
        }

        try
        {
            if (access.IsEnforced("WarehouseVoucher"))
                foreach (var item in voucher.WarehouseProductVouchers)
                    await ValidateStock(item.WarehouseProduct, item.Weight, voucher.Id);
            foreach (var productVoucher in voucher.WarehouseProductVouchers ?? [])
            {
                var transactionModel = new WarehouseTransactionVModel {
                    WarehouseProductId = productVoucher.WarehouseProductId,
                    WarehouseId = productVoucher.WarehouseProduct.WarehouseId,
                    WarehouseVoucherId = voucher.Id,
                    Weight = productVoucher.Weight,
                    TransactionType = WarehouseTransactionTypeEnum.خروج
                };

                if (!await AddTransaction(transactionModel, user)) return Forbid();
            }

            if (!await access.IsWriteAuthorityCurrentAsync(Ct)) return Forbid();
            voucher.Status = WarehouseVoucherStatusEnum.تحویل_شده;

            voucher.UserModify = user.FullName;
            voucher.UserModifyID = user.Id;
            voucher.ModifyDate = DateTime.Now;
            voucher.ModifyDateTxt = BaseServices.GetDateTimePersian();

            var oldVoucher = (WarehouseVoucher)db.Entry(voucher).OriginalValues.ToObject();
            await logSystemService.LogChange(oldVoucher, voucher, LogActionEnum.تغییر_وضعیت, user);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Ok();
        }
        catch (ArgumentException ex)
        {
            await transaction.RollbackAsync();
            return BadRequest(ex.Message);
        }
        catch (KeyNotFoundException ex)
        {
            await transaction.RollbackAsync();
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            await transaction.RollbackAsync();
            return Conflict(ex.Message);
        }
        catch (Exception)
        {
            return BadRequest();
        }
    }


    [HttpDelete]
    public async Task<IActionResult> DeleteWarehouseVoucher(Guid id)
    {
        if (id == Guid.Empty) return BadRequest();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, Ct);
        if (!await SqlTransactionLock.TryAcquireAsync(db, $"WarehouseVoucher:{id:D}", Ct))
            return Conflict("عملیات دیگری روی این حواله در حال انجام است.");
        if (!await CanVoucherAction(id, "Delete")) return Forbid();
        if (await IsManualWriteBlockedAsync(voucherId: id))
            return BadRequest(SystemWarehouseMessage);

        try
        {
            var warehouseVoucher = await db.WarehouseVouchers.Include(f => f.Transactions).FirstOrDefaultAsync(x => x.Id == id);

            if (warehouseVoucher == null)
                return NotFound("رکوردی یافت نشد!");

            if (warehouseVoucher.Status == WarehouseVoucherStatusEnum.تحویل_شده)
                return BadRequest("این حواله در وضعیت قابل حذف نیست.");

            var user = await userManager.GetUserAsync(HttpContext.User);

            if (!await access.IsWriteAuthorityCurrentAsync(Ct)) return Forbid();
            warehouseVoucher.IsDeleted = true;

            warehouseVoucher.UserModifyID = user.Id;
            warehouseVoucher.UserModify = user.FullName;
            warehouseVoucher.ModifyDate = DateTime.Now;
            warehouseVoucher.ModifyDateTxt = BaseServices.GetDateTimePersian();

            if (warehouseVoucher.Status == WarehouseVoucherStatusEnum.تحویل_شده)
            {
                foreach (var item in warehouseVoucher.Transactions ?? [])
                {
                    item.IsDeleted = true;

                    item.UserModifyID = user.Id;
                    item.UserModify = user.FullName;
                    item.ModifyDate = DateTime.Now;
                    item.ModifyDateTxt = BaseServices.GetDateTimePersian();
                }
            }

            await logSystemService.LogChange(warehouseVoucher, null, LogActionEnum.حذف, user);

            await db.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok();
        }
        catch (Exception)
        {
            await transaction.RollbackAsync();
            return BadRequest();
        }
    }
}
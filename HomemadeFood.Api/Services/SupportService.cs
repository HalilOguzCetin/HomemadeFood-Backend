using HomemadeFood.Api.Data;
using HomemadeFood.Api.DTOs.Support;
using HomemadeFood.Api.Entities;
using HomemadeFood.Api.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HomemadeFood.Api.Services;

public sealed class SupportFault(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

public sealed class SupportService(AppDbContext db) : ISupportService
{
    private static readonly string[] Statuses = ["Open", "InProgress", "Resolved", "Closed"];
    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    private static SupportTicketSummary Summary(SupportTicket t) => new(t.Id,t.Subject,t.Category,t.Context,t.OrderId,t.Status,t.Version,Utc(t.CreatedAtUtc),Utc(t.UpdatedAtUtc),t.OwnerUser.FullName);
    private static void Require(bool valid, int code, string message) { if (!valid) throw new SupportFault(code,message); }
    private static void Key(Guid id) => Require(id != Guid.Empty,400,"İstek kimliği zorunludur.");
    private static string Body(string value,int min) { var text=value.Trim();Require(text.Length>=min && text.Length<=2000,400,$"Mesaj {min} ile 2000 karakter arasında olmalıdır.");return text; }
    private static void Access(SupportTicket? t,int actor,bool admin) => Require(t!=null && (admin || t.OwnerUserId==actor),404,"Destek talebi bulunamadı.");

    public async Task<SupportPage> ListAsync(int actor,bool admin,int page,string? status,string? context,CancellationToken ct)
    {
        Require(page is >=1 and <=10000,400,"Geçerli bir sayfa seçin.");
        Require(status==null || Statuses.Contains(status),400,"Talep durumu geçersiz.");
        Require(context==null || context is "Customer" or "Producer",400,"Talep türü geçersiz.");
        var query=db.SupportTickets.AsNoTracking().Where(t=>admin || t.OwnerUserId==actor);
        if(status!=null)query=query.Where(t=>t.Status==status);
        if(context!=null)query=query.Where(t=>t.Context==context);
        var rows=await query.Include(t=>t.OwnerUser).OrderByDescending(t=>t.UpdatedAtUtc).ThenByDescending(t=>t.Id).Skip((page-1)*20).Take(21).ToListAsync(ct);
        return new(rows.Take(20).Select(Summary).ToList(),page,rows.Count>20);
    }
    public async Task<SupportTicketDetail> GetAsync(int id,int actor,bool admin,int? beforeMessageId,CancellationToken ct)
    {
        Require(beforeMessageId==null || beforeMessageId>0,400,"Mesaj sayfası geçersiz.");
        var ticket=await db.SupportTickets.AsNoTracking().Include(t=>t.OwnerUser).SingleOrDefaultAsync(t=>t.Id==id && (admin || t.OwnerUserId==actor),ct);
        Access(ticket,actor,admin);
        var query=db.SupportMessages.AsNoTracking().Where(m=>m.TicketId==id);
        if(beforeMessageId!=null)query=query.Where(m=>m.Id<beforeMessageId);
        var rows=await query.OrderByDescending(m=>m.Id).Take(51).ToListAsync(ct);
        var messages=rows.Take(50).Reverse().Select(m=>new SupportMessageResponse(m.Id,m.AuthorKind,m.Type,m.Body,m.FromStatus,m.ToStatus,Utc(m.CreatedAtUtc))).ToList();
        return new(Summary(ticket!),messages,rows.Count>50);
    }
    public async Task<(SupportTicketDetail Detail,bool Created)> CreateAsync(int actor,CreateSupportTicketRequest request,CancellationToken ct)
    {
        Key(request.RequestId);var text=Body(request.Body,10);var subject=request.Subject.Trim();
        Require(subject.Length is >=5 and <=120,400,"Konu 5 ile 120 karakter arasında olmalıdır.");
        Require(request.Context is "Customer" or "Producer",400,"Talep türü geçersiz.");
        Require(new[]{"Order","Delivery","Payment","Account","Other"}.Contains(request.Category),400,"Konu kategorisi geçersiz.");
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        // Serializes create quotas and duplicate requests for this owner only.
        var owners=await db.Users.FromSqlInterpolated($"SELECT * FROM `Users` WHERE `Id`={actor} FOR UPDATE").ToListAsync(ct);
        Require(owners.SingleOrDefault()?.IsActive==true,401,"Oturum doğrulanamadı.");
        var existing=await db.SupportTickets.SingleOrDefaultAsync(t=>t.OwnerUserId==actor && t.RequestId==request.RequestId,ct);
        if(existing!=null) {
            var firstBody=await db.SupportMessages.Where(m=>m.TicketId==existing.Id).OrderBy(m=>m.Id).Select(m=>m.Body).FirstAsync(ct);
            Require(existing.Subject==subject && existing.Category==request.Category && existing.Context==request.Context && existing.OrderId==request.OrderId && firstBody==text,409,"Aynı istek kimliği farklı içerikle kullanılamaz.");
            await tx.CommitAsync(ct);return(await GetAsync(existing.Id,actor,false,null,ct),false);
        }
        if(request.Context=="Producer")Require(await db.ProducerProfiles.AnyAsync(p=>p.UserId==actor,ct),400,"Üretici destek talebi için üretici profiliniz bulunmalıdır.");
        if(request.OrderId!=null) {
            var order=await db.Orders.AsNoTracking().Where(o=>o.Id==request.OrderId).Select(o=>new{o.CustomerId,ProducerUserId=o.ProducerProfile.UserId}).SingleOrDefaultAsync(ct);
            Require(order!=null && (request.Context=="Customer" ? order.CustomerId==actor : order.ProducerUserId==actor),400,"Sipariş bulunamadı veya bu talep için size ait değil.");
        }
        Require(await db.SupportTickets.CountAsync(t=>t.OwnerUserId==actor && (t.Status=="Open" || t.Status=="InProgress"),ct)<20,429,"Açık talep sınırına ulaştınız. Mevcut talebinizden devam edin.");
        var day=DateTime.UtcNow.AddDays(-1);
        Require(await db.SupportTickets.CountAsync(t=>t.OwnerUserId==actor && t.CreatedAtUtc>=day,ct)<30,429,"Günlük destek talebi sınırına ulaştınız.");
        var ticket=new SupportTicket{OwnerUserId=actor,RequestId=request.RequestId,Context=request.Context,Category=request.Category,Subject=subject,OrderId=request.OrderId};
        ticket.Messages.Add(new SupportMessage{AuthorUserId=actor,RequestId=request.RequestId,Body=text});
        db.SupportTickets.Add(ticket);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        return(await GetAsync(ticket.Id,actor,false,null,ct),true);
    }
    private async Task<SupportTicket> Locked(int id,int actor,bool admin,CancellationToken ct)
    {
        var rows=await db.SupportTickets.FromSqlInterpolated($"SELECT * FROM `SupportTickets` WHERE `Id`={id} FOR UPDATE").ToListAsync(ct);
        var ticket=rows.SingleOrDefault();Access(ticket,actor,admin);return ticket!;
    }
    private async Task<SupportMessage?> Duplicate(int id,Guid key,int actor,string text,string type,string? status,CancellationToken ct)
    {
        var old=await db.SupportMessages.SingleOrDefaultAsync(m=>m.TicketId==id && m.RequestId==key,ct);
        if(old!=null)Require(old.AuthorUserId==actor && old.Body==text && old.Type==type && (type!="StatusChanged" || old.ToStatus==status),409,"Aynı istek kimliği farklı içerikle kullanılamaz.");
        return old;
    }
    public async Task<SupportTicketDetail> ReplyAsync(int id,int actor,bool admin,ReplySupportRequest request,CancellationToken ct)
    {
        Key(request.RequestId);var text=Body(request.Body,2);
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        var ticket=await Locked(id,actor,admin,ct);
        if(await Duplicate(id,request.RequestId,actor,text,"Reply",null,ct)!=null){await tx.CommitAsync(ct);return await GetAsync(id,actor,admin,null,ct);}
        Require(ticket.Version==request.ExpectedVersion,409,"Talep güncellendi. Yenileyip mesajınızı tekrar gönderin.");
        Require(ticket.Status!="Closed",400,"Kapatılmış talebe mesaj eklenemez. Gerekirse yeni talep oluşturun.");
        Require(await db.SupportMessages.CountAsync(m=>m.TicketId==id && m.Type=="Reply",ct)<1000,429,"Bu talebin mesaj sınırına ulaşıldı.");
        var hour=DateTime.UtcNow.AddHours(-1);
        Require(await db.SupportMessages.CountAsync(m=>m.AuthorUserId==actor && m.CreatedAtUtc>=hour,ct)<(admin?300:60),429,"Mesaj gönderme sınırına ulaştınız. Daha sonra tekrar deneyin.");
        var previous=ticket.Status;
        if(!admin && ticket.Status=="Resolved")ticket.Status="Open";
        db.SupportMessages.Add(new SupportMessage{TicketId=id,AuthorUserId=actor,RequestId=request.RequestId,AuthorKind=admin?"Admin":"Requester",Body=text,FromStatus=previous!=ticket.Status?previous:null,ToStatus=previous!=ticket.Status?ticket.Status:null});
        ticket.Version++;ticket.UpdatedAtUtc=DateTime.UtcNow;
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return await GetAsync(id,actor,admin,null,ct);
    }
    public async Task<SupportTicketDetail> ChangeStatusAsync(int id,int actor,ChangeSupportStatusRequest request,CancellationToken ct)
    {
        Key(request.RequestId);var text=Body(request.Body,10);Require(Statuses.Contains(request.Status),400,"Talep durumu geçersiz.");
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        var ticket=await Locked(id,actor,true,ct);
        if(await Duplicate(id,request.RequestId,actor,text,"StatusChanged",request.Status,ct)!=null){await tx.CommitAsync(ct);return await GetAsync(id,actor,true,null,ct);}
        Require(ticket.Version==request.ExpectedVersion,409,"Talep güncellendi. Yenileyip tekrar deneyin.");
        Require(ticket.Status!=request.Status,400,"Talep zaten bu durumda.");
        db.SupportMessages.Add(new SupportMessage{TicketId=id,AuthorUserId=actor,RequestId=request.RequestId,AuthorKind="Admin",Type="StatusChanged",Body=text,FromStatus=ticket.Status,ToStatus=request.Status});
        ticket.Status=request.Status;ticket.Version++;ticket.UpdatedAtUtc=DateTime.UtcNow;
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return await GetAsync(id,actor,true,null,ct);
    }
}

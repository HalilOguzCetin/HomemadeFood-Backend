using System.Text.Json;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using Microsoft.EntityFrameworkCore;

internal static class SupportChecks
{
 public static async Task RunAsync(Func<DbContextOptions<AppDbContext>> options,
  Func<HttpMethod,string,User?,object?,int,Task<JsonElement>> send,Action<bool,string> check,User admin)
 {
  var get=HttpMethod.Get;var post=HttpMethod.Post;var put=HttpMethod.Put;
  User User(string key)=>new(){FullName="Support Test "+key,Email=key+"@support.test",PasswordHash="TEST-ONLY",IsActive=true,IsEmailVerified=true};
  var buyer=User("buyer");var stranger=User("stranger");var seller=User("seller");var quota=User("quota");
  var producer=new ProducerProfile{User=seller,BusinessName="Support Test Kitchen",IsApproved=true,VerificationStatus="Approved",Address="TEST",City="İstanbul"};
  var order=new Order{Customer=buyer,ProducerProfile=producer,Status="Delivered",TotalPrice=77,DeliveryAddress="TEST"};
  await using(var db=new AppDbContext(options())){db.AddRange(stranger,quota,order);await db.SaveChangesAsync();}
  async Task<JsonElement> Data(HttpMethod method,string path,User actor,object? body=null,int status=200)=>(await send(method,path,actor,body,status)).GetProperty("data");
  var createKey=Guid.NewGuid();
  object Create(Guid key,int? oid=null,string context="Customer",string body="This is a real test support request.")=>new{requestId=key,context,category="Delivery",subject="Test support request",body,orderId=oid};
  object Reply(Guid key,int version,string text="Test support reply")=>new{requestId=key,expectedVersion=version,body=text};
  object Status(Guid key,int version,string value)=>new{requestId=key,expectedVersion=version,status=value,body="Public test resolution and audit explanation."};
  await send(get,"/api/Support/tickets",null,null,401);
  await send(get,"/api/Admin/support-tickets",buyer,null,403);
  await send(get,"/api/Admin/support-tickets",seller,null,403);
  check(true,"Support endpoints require login; admin list rejects customer and producer");
  await send(post,"/api/Support/tickets",stranger,Create(Guid.NewGuid(),order.Id),400);
  await send(post,"/api/Support/tickets",buyer,Create(Guid.NewGuid(),order.Id,"Producer"),400);
  await send(post,"/api/Support/tickets",buyer,Create(Guid.Empty),400);
  await send(post,"/api/Support/tickets",buyer,Create(Guid.NewGuid(),body:"          "),400);
  await send(post,"/api/Support/tickets",buyer,Create(Guid.NewGuid(),body:new string('x',2001)),400);
  check(true,"Support validates ownership, producer context, request identifiers and trimmed bounded messages");
  var first=await Data(post,"/api/Support/tickets",buyer,Create(createKey,order.Id));var id=first.GetProperty("ticket").GetProperty("id").GetInt32();
  var again=await Data(post,"/api/Support/tickets",buyer,Create(createKey,order.Id));
  check(again.GetProperty("ticket").GetProperty("id").GetInt32()==id && again.GetProperty("messages").GetArrayLength()==1,"Repeated support create returns one durable ticket and initial message");
  await send(post,"/api/Support/tickets",buyer,Create(createKey,order.Id,body:"Changed request content with same identifier"),409);
  var producerTicket=await Data(post,"/api/Support/tickets",seller,Create(Guid.NewGuid(),order.Id,"Producer"));
  var producerId=producerTicket.GetProperty("ticket").GetProperty("id").GetInt32();
  var customerList=await Data(get,"/api/Support/tickets",buyer);var producerList=await Data(get,"/api/Support/tickets?context=Producer",seller);
  check(customerList.GetProperty("items").GetArrayLength()==1 && producerList.GetProperty("items").GetArrayLength()==1,"Customer and producer see only their own support requests");
  await send(get,$"/api/Support/tickets/{id}",stranger,null,404);
  await send(get,$"/api/Support/tickets/{id}",seller,null,404);
  await send(get,$"/api/Support/tickets/{producerId}",buyer,null,404);
  await send(post,$"/api/Support/tickets/{id}/messages",stranger,Reply(Guid.NewGuid(),1),404);
  await send(put,$"/api/Admin/support-tickets/{id}/status",buyer,Status(Guid.NewGuid(),1,"Resolved"),403);
  check(true,"Support threads and writes enforce ownership even when order belongs to the other participant");
  var replyKey=Guid.NewGuid();var replied=await Data(post,$"/api/Support/tickets/{id}/messages",buyer,Reply(replyKey,1));
  var repeated=await Data(post,$"/api/Support/tickets/{id}/messages",buyer,Reply(replyKey,1));
  check(replied.GetProperty("ticket").GetProperty("version").GetInt32()==2 && repeated.GetProperty("messages").GetArrayLength()==2,"Support reply retries do not duplicate messages or increment version again");
  await send(post,$"/api/Support/tickets/{id}/messages",buyer,Reply(replyKey,1,"Changed duplicate message"),409);
  await send(post,$"/api/Support/tickets/{id}/messages",buyer,Reply(Guid.NewGuid(),1),409);
  await Data(put,$"/api/Admin/support-tickets/{id}/status",admin,Status(Guid.NewGuid(),2,"InProgress"));
  var answered=await Data(post,$"/api/Support/tickets/{id}/messages",admin,Reply(Guid.NewGuid(),3,"Administrator public support response"));
  check(answered.GetProperty("messages").EnumerateArray().Any(m=>m.GetProperty("authorKind").GetString()=="Admin") && !answered.GetProperty("messages")[0].TryGetProperty("authorUserId",out _),"Administrator replies are visible to requester without exposing user identifiers");
  await Data(put,$"/api/Admin/support-tickets/{id}/status",admin,Status(Guid.NewGuid(),4,"Resolved"));
  var reopened=await Data(post,$"/api/Support/tickets/{id}/messages",buyer,Reply(Guid.NewGuid(),5,"My issue is still unresolved"));
  check(reopened.GetProperty("ticket").GetProperty("status").GetString()=="Open" && reopened.GetProperty("messages").EnumerateArray().Any(m=>m.GetProperty("fromStatus").GetString()=="Resolved" && m.GetProperty("toStatus").GetString()=="Open"),"Requester reply reopens resolved request and records the status change");
  await Data(put,$"/api/Admin/support-tickets/{id}/status",admin,Status(Guid.NewGuid(),6,"Closed"));
  await send(post,$"/api/Support/tickets/{id}/messages",buyer,Reply(Guid.NewGuid(),7),400);
  await send(post,$"/api/Support/tickets/{id}/messages",admin,Reply(Guid.NewGuid(),7),400);
  var statusKey=Guid.NewGuid();await Data(put,$"/api/Admin/support-tickets/{id}/status",admin,Status(statusKey,7,"Open"));
  var replayed=await Data(put,$"/api/Admin/support-tickets/{id}/status",admin,Status(statusKey,7,"Open"));
  check(replayed.GetProperty("ticket").GetProperty("version").GetInt32()==8,"Closed threads reject messages; explicit admin reopening is audited and retry-safe");
  async Task<int> Race(){try{await Data(post,$"/api/Support/tickets/{id}/messages",buyer,Reply(Guid.NewGuid(),8));return 200;}catch(Exception e)when(e.Message.Contains("got 409:")){return 409;}}
  var raced=await Task.WhenAll(Race(),Race());
  check(raced.Count(x=>x==200)==1 && raced.Count(x=>x==409)==1,"Concurrent support replies with one version accept exactly one write");
  var version=9;
  for(var i=0;i<45;i++){await Data(post,$"/api/Support/tickets/{id}/messages",admin,Reply(Guid.NewGuid(),version++,"History pagination test "+i));}
  var latest=await Data(get,$"/api/Support/tickets/{id}",buyer);var messages=latest.GetProperty("messages");
  var before=messages[0].GetProperty("id").GetInt32();var older=await Data(get,$"/api/Support/tickets/{id}?beforeMessageId={before}",buyer);
  var ids=messages.EnumerateArray().Select(x=>x.GetProperty("id").GetInt32()).ToHashSet();
  check(messages.GetArrayLength()==50 && latest.GetProperty("hasOlderMessages").GetBoolean() && older.GetProperty("messages").EnumerateArray().All(x=>!ids.Contains(x.GetProperty("id").GetInt32())),"Support message history is bounded and older pages do not duplicate entries");
  for(var i=0;i<20;i++)await Data(post,"/api/Support/tickets",quota,Create(Guid.NewGuid()));
  await send(post,"/api/Support/tickets",quota,Create(Guid.NewGuid()),429);
  var page1=await Data(get,"/api/Admin/support-tickets",admin);var page2=await Data(get,"/api/Admin/support-tickets?page=2",admin);
  var firstIds=page1.GetProperty("items").EnumerateArray().Select(t=>t.GetProperty("id").GetInt32()).ToHashSet();
  check(page1.GetProperty("items").GetArrayLength()==20 && page1.GetProperty("hasMore").GetBoolean() && page2.GetProperty("items").EnumerateArray().All(t=>!firstIds.Contains(t.GetProperty("id").GetInt32())),"Support open-ticket quota and admin pagination are enforced");
  await send(get,"/api/Support/tickets?status=NotAStatus",buyer,null,400);
  await send(get,"/api/Support/tickets?page=0",buyer,null,400);
  await using(var db=new AppDbContext(options())){var saved=await db.Orders.SingleAsync(o=>o.Id==order.Id);check(saved.Status=="Delivered" && saved.TotalPrice==77,"Support conversations do not change food orders, totals or payment state");}
 }
}

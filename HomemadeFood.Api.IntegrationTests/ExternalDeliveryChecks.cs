using System.Text.Json;
using HomemadeFood.Api.Data;
using HomemadeFood.Api.Entities;
using Microsoft.EntityFrameworkCore;
internal static class ExternalDeliveryChecks {
 public static async Task RunAsync(Func<DbContextOptions<AppDbContext>> options, Func<HttpMethod,string,User?,object?,int,Task<JsonElement>> send,Action<bool,string> check,User admin,User customer,User stranger,User producer,int producerId) {
 var post=HttpMethod.Post;var get=HttpMethod.Get;const string root="/api/ExternalDelivery";
 async Task<JsonElement> Data(HttpMethod m,string u,User actor,object? body=null)=>(await send(m,u,actor,body,200)).GetProperty("data");
 async Task<int> Order(string status="Ready") {await using var db=new AppDbContext(options());var o=new Order{CustomerId=customer.Id,ProducerProfileId=producerId,Status=status,DeliveryAddress="Test destination",DeliveryLatitude=41.02,DeliveryLongitude=29.04,TotalPrice=100};db.Add(o);await db.SaveChangesAsync();return o.Id;}
 var order=await Order();
 await send(post,root+"/demo/requests",null,new{orderId=order},401);await send(post,root+"/demo/requests",customer,new{orderId=order},403);check(true,"Only administrators can request demo deliveries");
 await send(post,root+"/requests",admin,new{orderId=order},503);check(true,"Unconfigured live provider fails closed");
 await send(post,root+"/demo/requests",admin,new{orderId=0},400);await send(post,root+"/demo/requests",admin,new{orderId=await Order("Pending")},409);check(true,"Invalid and unaccepted orders rejected");
 var d=await Data(post,root+"/demo/requests",admin,new{orderId=order});var id=d.GetProperty("id").GetInt64();
 check(d.GetProperty("isDemo").GetBoolean()&&d.GetProperty("externalReference").GetString()!.StartsWith("demo-"),"Demo status and reference explicitly persisted");
 check((await Data(post,root+"/demo/requests",admin,new{orderId=order})).GetProperty("id").GetInt64()==id,"Repeated creation is idempotent");
 await Data(get,root+$"/orders/{order}",customer);await Data(get,root+$"/orders/{order}",producer);await send(get,root+$"/orders/{order}",stranger,null,404);check(true,"Owner access and cross-account isolation");
 var url=root+$"/demo/{id}/events";await send(post,url,customer,new{expectedVersion=1,status="Assigned"},403);await send(post,url,admin,new{expectedVersion=1,status="Delivered"},409);await send(post,url,admin,new{expectedVersion=1,status="Unknown"},400);check(true,"Unauthorized, skipped and unknown events rejected");
 var version=1;
 foreach(var status in new[]{"Assigned","AtPickup","PickedUp","AtDropoff","Delivered"}) {d=await Data(post,url,admin,new{expectedVersion=version,status});version=d.GetProperty("version").GetInt32();check((await Data(post,url,admin,new{expectedVersion=version-1,status})).GetProperty("version").GetInt32()==version,"Duplicate event has no side effects: "+status);}
 await send(post,url,admin,new{expectedVersion=version,status="Assigned"},409);
 await using(var db=new AppDbContext(options())) {var final=await db.Orders.FindAsync(order);var delivery=await db.Deliveries.FindAsync(id);check(final!.Status=="Delivered"&&delivery!.DeliveredAt!=null&&delivery.PickedUpAt!=null&&final.TotalPrice==100,"Order and delivery timestamps synchronized without changing payment");check(!await db.DeliveryAssignments.AnyAsync(x=>x.DeliveryId==id),"No internal courier assignment created");check(await db.DeliveryEvents.CountAsync(x=>x.DeliveryId==id)==6,"Audit events are not duplicated");}
 var returned=await Order();d=await Data(post,root+"/demo/requests",admin,new{orderId=returned});id=d.GetProperty("id").GetInt64();version=1;url=root+$"/demo/{id}/events";
 foreach(var status in new[]{"Assigned","AtPickup","PickedUp","Returning","Returned"}) {d=await Data(post,url,admin,new{expectedVersion=version,status});version=d.GetProperty("version").GetInt32();}check(d.GetProperty("orderStatus").GetString()=="Cancelled","Returned order is not delivered");
 var preparing=await Order("Preparing");d=await Data(post,root+"/demo/requests",admin,new{orderId=preparing});id=d.GetProperty("id").GetInt64();url=root+$"/demo/{id}/events";await Data(post,url,admin,new{expectedVersion=1,status="Assigned"});await Data(post,url,admin,new{expectedVersion=2,status="AtPickup"});await send(post,url,admin,new{expectedVersion=3,status="PickedUp"},409);await send(post,url,admin,new{expectedVersion=1,status="Cancelled"},409);check(true,"Pickup requires ready food; stale event versions rejected");
 d=await Data(post,url,admin,new{expectedVersion=3,status="Cancelled"});check(d.GetProperty("orderStatus").GetString()=="Preparing","Cancelling transport does not cancel food order");check(!(await Data(get,"/api/Auth/profile",producer)).GetProperty("canUseCourierMode").GetBoolean(),"Internal courier capability removed");
 var cancelledVersion=d.GetProperty("version").GetInt32();var reference=d.GetProperty("externalReference").GetString();
 await send(post,root+$"/demo/{id}/retry",customer,new{expectedVersion=cancelledVersion},403);
 d=await Data(post,root+$"/demo/{id}/retry",admin,new{expectedVersion=cancelledVersion});
 check(d.GetProperty("status").GetString()=="AwaitingAssignment"&&d.GetProperty("externalReference").GetString()!=reference,"Cancelled transport can be explicitly retried with a new demo reference");
 var repeated=await Data(post,root+$"/demo/{id}/retry",admin,new{expectedVersion=cancelledVersion});
 check(repeated.GetProperty("version").GetInt32()==d.GetProperty("version").GetInt32(),"Repeating a transport retry does not create duplicate events");
 await send(post,root+$"/demo/{id}/retry",admin,new{expectedVersion=1},409);
 await send(get,root+"/eligible-orders",customer,null,403);
 await send(get,root+"/eligible-orders?page=0",admin,null,400);
 var eligible=await Data(get,root+"/eligible-orders",admin);
 check(!eligible.EnumerateArray().Any(x=>x.GetProperty("orderId").GetInt32()==preparing),"Orders already assigned transport are excluded from new requests");
 await using(var db=new AppDbContext(options())) {
    var sample=await db.Deliveries.FirstAsync(x=>x.IsExternal);
    for(var i=0;i<51;i++) {
       var extra=new Order{CustomerId=customer.Id,ProducerProfileId=producerId,Status="Ready",DeliveryAddress="Pagination fixture",DeliveryLatitude=41,DeliveryLongitude=29};
       db.Add(new Delivery{Order=extra,DeliveryProviderId=sample.DeliveryProviderId,ServiceAreaId=sample.ServiceAreaId,IsExternal=true,IsDemo=true,ExternalReference="demo-page-"+i});
    }
    await db.SaveChangesAsync();
 }
 var firstPage=(await Data(get,root+"/admin?page=1",admin)).GetProperty("deliveries");
 var secondPage=(await Data(get,root+"/admin?page=2",admin)).GetProperty("deliveries");
 check(firstPage.GetArrayLength()==50&&secondPage.GetArrayLength()>0&&!firstPage.EnumerateArray().Any(a=>secondPage.EnumerateArray().Any(b=>a.GetProperty("id").GetInt64()==b.GetProperty("id").GetInt64())),"Delivery history pagination reaches older entries without duplicate rows");

 }
}

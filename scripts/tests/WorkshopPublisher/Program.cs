using RackTide.Workshop;

var checks=0;
void Check(bool valid,string name){if(!valid)throw new Exception(name);checks++;Console.WriteLine("PASS "+name);}
void Reject(Action action,string name,string? expected=null){try{action();}catch(InvalidOperationException ex){Check(expected==null||ex.Message.Contains(expected),name);return;}throw new Exception(name);}
const ulong parent=100,child=200;
var reads=0;var adds=0;
var existing=DependencyPublisher.Ensure(parent,child,(p,c)=>{reads++;return p==parent&&c==child;},(p,c)=>{adds++;return new(1,p,c);});
Check(existing==DependencyState.AlreadyPresent&&reads==1&&adds==0,"An existing exact dependency is verified without adding it again");

foreach(var result in new[]{1,29}){
 reads=0;adds=0;
 var state=DependencyPublisher.Ensure(parent,child,(p,c)=>{Check(p==parent&&c==child,"Fresh query retains the requested pair");return ++reads==2;},(p,c)=>{adds++;return new(result,p,c);});
 Check(state==(result==1?DependencyState.Added:DependencyState.AlreadyPresent)&&reads==2&&adds==1,"OK and racing DuplicateRequest both require a fresh exact-pair confirmation: "+result);
}
foreach(var code in new[]{15,16,21,34,0}){
 reads=0;
 Reject(()=>DependencyPublisher.Ensure(parent,child,(p,c)=>++reads>1,(p,c)=>new(code,0,0)),"Genuine Steam failure retains its result code even with empty receipt IDs: "+code,"Steam EResult "+code);
 Check(reads==1,"A genuine failure is not rescued by a later successful read");
}
foreach(var code in new[]{1,29})foreach(var receipt in new[]{new DependencyReceipt(code,999,child),new DependencyReceipt(code,parent,999),new DependencyReceipt(code,child,parent)}){
 Reject(()=>DependencyPublisher.Ensure(parent,child,(p,c)=>false,(p,c)=>receipt),"Wrong or swapped receipt IDs cannot acknowledge the requested dependency: "+receipt);
}
foreach(var code in new[]{1,29})Reject(()=>DependencyPublisher.Ensure(parent,child,(p,c)=>false,(p,c)=>new(code,p,c)),"An unconfirmed dependency is rejected after receipt: "+code);

adds=0;
Reject(()=>DependencyPublisher.Ensure(parent,child,(p,c)=>throw new InvalidOperationException("Query unavailable"),(p,c)=>{adds++;return new(1,p,c);}),"Initial read failure is surfaced");
Check(adds==0,"Initial read failure makes no native write");
reads=0;adds=0;
Reject(()=>DependencyPublisher.Ensure(parent,child,(p,c)=>{if(++reads==2)throw new InvalidOperationException("Query unavailable");return false;},(p,c)=>{adds++;return new(1,p,c);}),"Post-add read failure is surfaced");
Check(adds==1,"An uncertain native result is never automatically replayed");

var pairs=new HashSet<(ulong,ulong)>{(parent,999)};adds=0;
DependencyState Ensure()=>DependencyPublisher.Ensure(parent,child,(p,c)=>pairs.Contains((p,c)),(p,c)=>{adds++;pairs.Add((p,c));return new(1,p,c);});
Check(Ensure()==DependencyState.Added&&Ensure()==DependencyState.AlreadyPresent&&adds==1&&pairs.Contains((parent,999)),"Repeated reconciliation preserves unrelated dependencies and adds the missing pair only once");

foreach(var pair in new[]{(0UL,child),(parent,0UL),(ulong.MaxValue,child),(parent,ulong.MaxValue),(parent,parent)}){
 var calls=0;try{DependencyPublisher.Ensure(pair.Item1,pair.Item2,(p,c)=>{calls++;return true;},(p,c)=>{calls++;return new(1,p,c);});throw new Exception("Invalid pair accepted");}catch(ArgumentException){Check(calls==0,"Invalid pairs cannot trigger a query or mutation");}
}
Console.WriteLine($"{checks} Workshop dependency checks passed. No Steam client or network access used.");

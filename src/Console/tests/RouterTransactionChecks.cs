using RackPilot;
using RT = RackPilot.RouterTransactions;

static class RouterTransactionChecks
{
    public static void Run(Action<bool,string> check)
    {
        void reject(Action action,string name)
        { var caught=false;try{action();}catch(Exception){caught=true;}check(caught,name); }
        RT.Route Value(string? ip = null) => new(-1,1011,ip,243,null);
        RT.Prepared<Node> Review(Model m, Node target, string operation="router.route.add", int id=-1, RT.Route? value=null)
            => RT.Review(m.Registry,target,n=>n.Key,n=>n.State.Asn,m.Capture,new(operation,id,value??Value()));
        void Apply(Model m,RT.Prepared<Node> plan,Node target,string operation="router.route.add",int id=-1,RT.Route? value=null)
            => plan.Apply(m.Registry,target,n=>n.Key,n=>n.State.Asn,m.Capture,m.Enter,
                n=>{if(operation!="router.route.add")m.Delete(n,id);if(operation!="router.route.delete")m.Add(n,value??Value());},m.Restore,()=>m.Refreshes++);
        void Counts(Model m,int a,int b,string label) => check(m.A.State.Routes.Length==a&&m.B.State.Routes.Length==b,label);

        var baseline=new Model(true);baseline.Add(baseline.A,Value());
        Counts(baseline,1,2,"Native-flow model reproduces the unguarded alias bug");
        var m=new Model(true);var plan=Review(m,m.A);Apply(m,plan,m.A);
        Counts(m,1,1,"Scoped native enumeration creates exactly one translation per physical peer");
        check(m.A.State.Routes[0].Id==5&&m.B.State.Routes[0].Id==6,"Native peer-local route IDs are retained");
        check(m.LastScope.Count==3&&m.LastScope.Any(n=>n.Key==3),"Other ASNs remain visible inside native calculations");
        check(m.Scope==null,"Scoped enumeration is cleared after success");
        check(m.Foreign.State.Routes.Length==0,"Foreign ASN configuration is untouched");

        var repeated=new Model(true);var alias=new Node(repeated.B.Key,repeated.B.Store);repeated.Registry.Add(alias);
        Apply(repeated,Review(repeated,repeated.A),repeated.A);
        Counts(repeated,1,1,"Distinct managed wrappers for the same native pointer do not duplicate propagation");

        m=new Model(true);plan=Review(m,m.B);Apply(m,plan,m.B);
        Counts(m,1,1,"Adding from the aliased router also propagates once");
        m=new Model(true);m.A.State=m.A.State with{Asn=0};m.B.State=m.B.State with{Asn=0};
        plan=Review(m,m.A);check(plan.Members.Count==1,"ASN zero snapshots only the selected router");Apply(m,plan,m.A);
        Counts(m,1,0,"ASN zero remains local");

        m=new Model(true);m.A.State=m.A.State with{Asn=-1};Apply(m,Review(m,m.A),m.A);
        Counts(m,1,0,"Nonpositive ASN never propagates");
        m=new Model(true);m.B.State=m.B.State with{Asn=999};Apply(m,Review(m,m.A),m.A);
        Counts(m,1,0,"Different ASN never receives the new translation");

        m=new Model(true);Apply(m,Review(m,m.A),m.A);
        var edit=Value("192.0.2.0/24");plan=Review(m,m.A,"router.route.edit",5,edit);Apply(m,plan,m.A,"router.route.edit",5,edit);
        check(m.A.State.Routes.Single().Id==6&&m.B.State.Routes.Single().Id==7&&m.B.State.Routes.Single().SourceIp==edit.SourceIp,"Edit removes one old rule and adds one new rule per peer");
        plan=Review(m,m.B,"router.route.delete",7);Apply(m,plan,m.B,"router.route.delete",7);
        Counts(m,0,0,"Deleting from the peer keeps intended ASN propagation");

        m=new Model(true);m.Add(m.A,Value()); // Existing damaged 1 / 2 state.
        plan=Review(m,m.B,"router.route.delete",6);Apply(m,plan,m.B,"router.route.delete",6);
        Counts(m,0,1,"Deleting one existing duplicate leaves other duplicates alone and removes one matching peer rule");
        m=new Model(true);m.Add(m.A,Value());Apply(m,Review(m,m.A),m.A);
        Counts(m,2,3,"Adding does not silently clean pre-existing duplicate rule tables");

        m=new Model(true);var beforeA=m.Capture(m.A);var beforeB=m.Capture(m.B);m.FailApply=2;
        plan=Review(m,m.A);reject(()=>Apply(m,plan,m.A),"Injected peer failure is returned to the caller");
        check(beforeA.Same(m.Capture(m.A))&&beforeB.Same(m.Capture(m.B)),"All peers, null fields and allocators roll back after a partial native failure");
        check(m.Scope==null&&m.Refreshes==1,"Failure clears the scope and requests route reevaluation");

        m=new Model(true);m.A.State=m.A.State with{Routes=new[]{new RT.Route(1,11,"",22,null)},Subnets=new[]{new RT.Subnet(11,null)}};
        m.B.State=m.B.State with{Routes=new[]{new RT.Route(2,11,null,22,"")}};
        beforeA=m.Capture(m.A);beforeB=m.Capture(m.B);m.FailApply=2;
        plan=Review(m,m.A);reject(()=>Apply(m,plan,m.A),"Mixed null/empty state tolerates a failed write");
        check(beforeA.Same(m.Capture(m.A))&&beforeB.Same(m.Capture(m.B)),"Rollback preserves raw null versus empty, subnet fields and list order");

        m=new Model(true);m.BadDelta=true;beforeA=m.Capture(m.A);beforeB=m.Capture(m.B);
        plan=Review(m,m.A);reject(()=>Apply(m,plan,m.A),"Incorrect native postcondition is rejected");
        check(beforeA.Same(m.Capture(m.A))&&beforeB.Same(m.Capture(m.B)),"Postcondition failure rolls back the full ASN group");

        m=new Model(true);m.FailApply=2;m.FailRestore=2;plan=Review(m,m.A);Exception? rollback=null;
        try{Apply(m,plan,m.A);}catch(Exception ex){rollback=ex;}
        check(rollback is AggregateException&&rollback.Message.Contains("incomplete")&&m.Restored.Contains(1)&&m.Restored.Contains(2),"A failed peer restore does not prevent other restores and is reported as incomplete");
        check(m.Scope==null,"Incomplete rollback still releases the scoped enumeration");

        m=new Model(true);plan=Review(m,m.A);m.B.State=m.B.State with{NextId=77};
        reject(()=>Apply(m,plan,m.A),"Changed peer allocator invalidates a preview");
        check(m.Mutations==0&&m.Restored.Count==0&&m.B.State.NextId==77,"A stale preview never mutates or restores over newer state");
        m=new Model(true);plan=Review(m,m.A);m.Registry.Add(new(4,new(1307,50)));
        reject(()=>Apply(m,plan,m.A),"A new ASN peer invalidates the preview");
        check(m.Mutations==0&&m.Restored.Count==0,"Changed ASN membership fails before any write");
        m=new Model(true);plan=Review(m,m.A);m.Registry.RemoveAll(n=>n.Key==2);
        reject(()=>Apply(m,plan,m.A),"A disappeared peer invalidates the preview");
        m=new Model(true);plan=Review(m,m.A);m.Registry.Add(new(m.B.Key,m.B.Store));Apply(m,plan,m.A);
        Counts(m,1,1,"Extra registry aliases do not invalidate unchanged physical membership");
        m=new Model();m.A.State=m.A.State with{NextId=int.MaxValue};reject(()=>Review(m,m.A),"Allocator overflow is rejected before mutation");
        m=new Model();m.A.State=m.A.State with{NextId=0,Routes=new[]{new RT.Route(0,1,null,2,null)}};
        reject(()=>Review(m,m.A,"router.route.delete",0),"An allocator that native snapshot restore would clamp is rejected even for deletion");
        m=new Model();m.A.State=m.A.State with{Routes=new[]{new RT.Route(5,1,null,2,null)}};reject(()=>Review(m,m.A),"Colliding allocator is rejected");
        reject(()=>RT.Unique(new[]{new Node(0,new(1,1))},n=>n.Key),"Missing native identity fails closed");
        reject(()=>Review(new Model(),new Model().A,"not-a-translation"),"Unsupported translation operation is rejected");
    }

    sealed class Storage(int asn,int next)
    { public RT.State State=new(asn,next,new[]{new RT.Subnet(1001,"10.100.1.0/24")},Array.Empty<RT.Route>()); }
    sealed class Node(long key,Storage store)
    {
        public long Key=key;public Storage Store=store;
        public RT.State State {get=>Store.State;set=>Store.State=value;}
    }
    // Independent model of the observed native enumeration/add/remove contract.
    // This is not a native Unity test; it exposes aliases and partial failures.
    sealed class Model
    {
        public Node A=new(1,new(1307,5)),B=new(2,new(1307,6)),Foreign=new(3,new(999,20));
        public List<Node> Registry;
        public IReadOnlyList<Node>? Scope;
        public IReadOnlyList<Node> LastScope=Array.Empty<Node>();
        public long FailApply,FailRestore;
        public bool BadDelta;
        public int Refreshes,Mutations;
        public HashSet<long> Restored=new();
        public Model(bool alias=false) {Registry=new(){A,B,Foreign};if(alias)Registry.Add(B);}
        public RT.State Capture(Node n)=>n.State with{Routes=n.State.Routes.ToArray(),Subnets=n.State.Subnets.ToArray()};
        public IDisposable Enter(IReadOnlyList<Node> nodes) {Scope=LastScope=nodes;return new Release(()=>Scope=null);}
        public void Add(Node target,RT.Route value)
        {
            Mutations++;
            void Append(Node n)
            {
                var s=n.State;n.State=s with{NextId=s.NextId+1,Routes=s.Routes.Append(value with{Id=s.NextId}).ToArray()};
                if(n.Key==FailApply)throw new InvalidOperationException("Injected native peer failure");
            }
            Append(target);
            if(target.State.Asn>0)foreach(var n in Scope??Registry)
                if(n.Key!=target.Key&&n.State.Asn==target.State.Asn){Append(n);if(BadDelta)Append(n);}
        }
        public void Delete(Node target,int id)
        {
            Mutations++;var old=target.State.Routes.Single(r=>r.Id==id);
            void Remove(Node n,Func<RT.Route,bool> match)
            {
                var rows=n.State.Routes.ToList();var at=rows.FindIndex(r=>match(r));if(at>=0)rows.RemoveAt(at);
                n.State=n.State with{Routes=rows.ToArray()};
            }
            Remove(target,r=>r.Id==id);
            if(target.State.Asn>0)foreach(var n in Scope??Registry)
                if(n.Key!=target.Key&&n.State.Asn==target.State.Asn)Remove(n,r=>r.SameContent(old));
        }
        public void Restore(Node n,RT.State s) {Restored.Add(n.Key);if(n.Key==FailRestore)throw new InvalidOperationException("Injected restore failure");n.State=s;}
    }
    sealed class Release(Action release):IDisposable {public void Dispose()=>release();}
}

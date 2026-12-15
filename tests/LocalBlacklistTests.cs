using AstralPartySimpleStats;

internal static class LocalBlacklistTests
{
    public static void Run()
    {
        var dir = Path.Combine(Path.GetTempPath(), "astral-blacklist-test-"+Guid.NewGuid().ToString("N"));
        void Check(bool value) { if (!value) throw new Exception("Local blacklist assertion failed"); }
        try
        {
            Check(BlacklistViewModel.CountLabel(33)=="33/∞");
            Check(BlacklistViewModel.RoomFriendStatus(false,false,false)==0);
            Check(BlacklistViewModel.RoomFriendStatus(false,false,true)==1);
            Check(BlacklistViewModel.RoomFriendStatus(false,true,false)==2);
            Check(BlacklistViewModel.RoomFriendStatus(false,true,true)==2);
            Check(BlacklistViewModel.RoomFriendStatus(true,false,true)==2);
            Check(BlacklistViewModel.RoomFriendStatus(true,true,false)==2);
            Check(BlacklistViewModel.NativeDisplayIds(new long[]{3,1,2},new long[]{2,4,5,0,99},99).SequenceEqual(new long[]{3,1,2,4,5}));
            var nativeServer=Enumerable.Range(1,30).Select(x=>(long)x).ToArray();
            var nativeLocal=Enumerable.Range(31,15).Select(x=>(long)x).ToArray();
            Check(BlacklistViewModel.NativeDisplayIds(nativeServer,nativeLocal,100).Length==45);
            Check(nativeServer.Length==30 && nativeLocal.Length==15);
            Check(BlacklistViewModel.NativeDisplayIds(nativeServer.Skip(1).Append(31),nativeLocal,100).Length==44);
            Check(BlacklistViewModel.NativeDisplayIds(nativeServer.Skip(1).Append(31),nativeLocal.Skip(1),100).Length==44);
            Check(BlacklistViewModel.ScrollStart(0,35,8,1)==1);
            Check(BlacklistViewModel.ScrollStart(27,35,8,8)==27);
            Check(BlacklistViewModel.ScrollStart(2,35,8,-8)==0);
            Check(BlacklistViewModel.ScrollStart(20,3,8,1)==0);
            Check(!BlacklistViewModel.UseLocalForNewBlock(-1,1));
            Check(!BlacklistViewModel.UseLocalForNewBlock(29,0));
            Check(BlacklistViewModel.UseLocalForNewBlock(30,0));
            Check(BlacklistViewModel.UseLocalForNewBlock(29,1));
            Check(BlacklistViewModel.UseLocalForNewBlock(30,1));
            var a = new LocalBlacklistStore(dir);
            Check(!a.Add(3,"offline")); a.Select(100);
            Check(!a.Add(100,"self")); Check(!a.Add(0,"invalid"));
            for (var i=1;i<=45;i++) Check(a.Add(i,"player-"+i));
            Check(a.Count==45 && !a.Add(1,"duplicate"));
            var profile = new LocalBlockProfile(42,123,456,789);
            Check(a.UpdateProfile(45,"updated-name",profile));
            Check(!a.UpdateProfile(45,"updated-name",profile));
            Check(!a.UpdateProfile(99,"missing",profile));
            Check(!a.UpdateProfile(45,"invalid",new LocalBlockProfile(0,0,0,0)));
            File.WriteAllText(Path.Combine(dir,"400.json"),"[{\"PlayerId\":7,\"Name\":\"legacy\"}]");
            var legacy = new LocalBlacklistStore(dir); legacy.Select(400);
            Check(legacy.Entries().Single().Profile == null);
            Check(legacy.UpdateProfile(7,"legacy",profile));
            legacy.Select(0); legacy.Select(400);
            Check(legacy.Entries().Single().Profile == profile);
            var b = new LocalBlacklistStore(dir); b.Select(100);
            Check(b.Entries().Single(x=>x.PlayerId==45).Profile==profile);
            Check(b.Count==45 && b.Contains(45)); b.Select(200); Check(b.Count==0 && !b.Contains(45));
            Check(b.Add(100,"other")); b.Select(100); Check(b.Count==45 && !b.Contains(100));
            Check(b.Remove(45) && !b.Remove(45)); b.Select(0); Check(b.Count==0);
            b.Select(100); Check(b.Count==44 && !b.Contains(45));
            File.WriteAllText(Path.Combine(dir,"300.json"),"invalid JSON");
            try { b.Select(300); throw new Exception("Corruption should fail"); } catch (System.Text.Json.JsonException) { }
            Check(b.AccountId==0 && b.Count==0 && !b.Add(1,"test"));
            Check(File.ReadAllText(Path.Combine(dir,"300.json"))=="invalid JSON");
            Check(!Directory.GetFiles(dir,"*.tmp").Any());
            var server = new[] { new LocalBlockEntry(1,"server-name"), new LocalBlockEntry(2,""), new LocalBlockEntry(3,"server-only") };
            var local = new[] { new LocalBlockEntry(1,"old-name"), new LocalBlockEntry(2,"local-name"), new LocalBlockEntry(4,"local-only") };
            var merged = BlacklistViewModel.Merge(server,local);
            Check(merged.Length==4 && merged.Count(x=>x.Server)==3 && merged.Count(x=>x.Local)==3);
            Check(BlacklistViewModel.CountLabel(merged.Length)=="4/∞");
            var full=Enumerable.Range(1,30).Select(x=>new LocalBlockEntry(x,"s"+x)).ToArray();
            var overflow=Enumerable.Range(31,3).Select(x=>new LocalBlockEntry(x,"l"+x)).ToArray();
            Check(BlacklistViewModel.CountLabel(BlacklistViewModel.Merge(full,overflow).Length)=="33/∞");
            var released=full.Skip(1).ToArray();
            Check(BlacklistViewModel.Merge(released,overflow).Length==32);
            var promoted=released.Append(overflow[0]);
            Check(BlacklistViewModel.Merge(promoted,overflow).Length==32);
            Check(BlacklistViewModel.Merge(promoted,overflow.Skip(1)).Length==32);
            Check(merged[0] == new BlacklistViewEntry(1,"server-name",true,true));
            Check(merged[1] == new BlacklistViewEntry(2,"local-name",true,true));
            Check(merged[2] == new BlacklistViewEntry(3,"server-only",true,false));
            Check(merged[3] == new BlacklistViewEntry(4,"local-only",false,true));
            Check(BlacklistViewModel.Merge(server,local.Where(x=>x.PlayerId!=1))[0] == new BlacklistViewEntry(1,"server-name",true,false));
            Check(BlacklistViewModel.Merge(Array.Empty<LocalBlockEntry>(),local).All(x=>x.Local && !x.Server));
            Check(BlacklistViewModel.Filter(merged,"LOCAL-NAME",0).Single().PlayerId==2);
            Check(BlacklistViewModel.Filter(merged,"4",2).Single().PlayerId==4);
            Check(BlacklistViewModel.Filter(merged,"",1).Select(x=>x.Name).SequenceEqual(new[]{"local-name","local-only","server-name","server-only"}));
            b.Select(100);
            b.Export(new[]{new LocalBlockEntry(60,"new"),new LocalBlockEntry(100,"self"),new LocalBlockEntry(1,"duplicate")});
            try { b.Export(Array.Empty<LocalBlockEntry>()); throw new Exception("Overwrite should fail"); } catch(IOException) { }
            Check(b.Import()==1 && b.Contains(60) && !b.Contains(100)); Check(b.Import()==0);
            File.WriteAllText(b.TransferPath,"[null]");
            try { b.Import(); throw new Exception("Invalid import should fail"); } catch(InvalidDataException) { }
            Check(b.Contains(60));
            Console.WriteLine("PASS transfer and search/sort");
            Console.WriteLine("PASS unified blacklist merge and source separation");
            Console.WriteLine("PASS local blacklist persistence, account separation, no 30-entry cap, duplicate/self rejection, corrupt-file protection");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir,true); }
    }
}

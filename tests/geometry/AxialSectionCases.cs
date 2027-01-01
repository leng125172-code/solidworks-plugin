using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class AxialSectionCases {
    internal static void Run(Action<bool,string> assert){
        foreach(string v in new[]{null,""," ","/","--","…"," R3","R3 ","R\n3"})
            assert(!SectionDesign.HasRevision(v),"missing section revision");
        foreach(string v in new[]{"A","0","R2.1","设计-甲"})
            assert(SectionDesign.HasRevision(v),"valid section revision");
        var empty=Array.Empty<string>();
        void Reject(string[] global,string[] local,string[] drawing,string name){
            try{SectionDesign.Route(global,local,drawing,true);}
            catch(InvalidDataException e) when(e.Message.StartsWith("J13 ")){assert(true,name);return;}
            throw new Exception(name);
        }
        foreach(string prop in new[]{"SWP_EdgeFinish","SWP_Pocket","SWP_Raised","SWP_Relief","SWP_Seal",
            "SWP_Keyway","SWP_Shaft","SWP_Undercut","SWP_Channel"}){
            string digest=prop=="SWP_Shaft"?SectionDesign.Shaft:prop=="SWP_Undercut"?SectionDesign.Groove:
                prop=="SWP_Channel"?SectionDesign.Channel:SectionDesign.Axial;
            string other=digest==SectionDesign.Channel?SectionDesign.Axial:SectionDesign.Channel;
            var local=new[]{prop.ToLowerInvariant(),"Description"};
            var drawing=new[]{digest.ToLowerInvariant()};
            assert(SectionDesign.Route(empty,local,empty,false)==digest,"first fill "+prop);
            assert(SectionDesign.Route(empty,local,drawing,true)==digest,"approved "+prop);
            Reject(empty,local,new[]{SectionDesign.Layers},"mixed layer design "+prop);
            Reject(empty,empty,new[]{SectionDesign.Layers,digest},"mixed layer digest "+prop);
            Reject(empty,local,empty,"missing digest "+prop);
            Reject(empty,empty,drawing,"missing design "+prop);
            Reject(local,empty,drawing,"global record "+prop);
            Reject(empty,local,new[]{other},"changed design type "+prop);
            Reject(empty,local,new[]{digest,other},"two seals "+prop);
            Reject(empty,new[]{prop,"SWP_Hole_1"},drawing,"hole conflict "+prop);
            Reject(new[]{"SWP_Holes"},local,drawing,"global schedule conflict "+prop);
            Reject(empty,new[]{prop,prop=="SWP_Seal"?"SWP_Keyway":"SWP_Seal"},drawing,"two records "+prop);
        }
        assert(SectionDesign.Route(empty,new[]{"SWP_Holes","SWP_Hole_1"},empty,true)==null,"ordinary hole schedule");
        foreach(var local in new[]{empty,new[]{"SWP_Holes","SWP_Hole_1"}})
            assert(SectionDesign.Route(empty,local,new[]{SectionDesign.Layers.ToLowerInvariant()},true)==SectionDesign.Layers,
                "sealed layered plate with optional schedule");
        foreach(bool vertical in new[]{true,false}){
            var m=new double[13];
            m[vertical?4:0]=1;m[vertical?2:5]=1;m[vertical?6:7]=-1;
            m[9]=.1;m[10]=.2;m[12]=.75;
            var line=new double[35];line[0]=line[2]=1;
            line[vertical?4:5]=line[vertical?7:8]=.2;
            line[vertical?5:4]=.05;line[vertical?8:7]=.16;
            void Check(string name,bool ok=false,string label="B",double scale=.75,double at=200){
                try{AxialSectionCheck.Verify(vertical,label,m,.75,scale,line,at,55,155);}
                catch(InvalidDataException ex) when(ex.Message.StartsWith("J14 ")){assert(!ok,name);return;}
                assert(ok,name);
            }
            Check("retained section",true);
            Check("missing label",label:" ");
            Check("wrong cutting station",at:201);
            Check("wrong scale",scale:.5);
            m[vertical?2:5]=-1;
            Check("mirrored cut");
            m[vertical?6:7]=1;
            Check("opposite direction",true);
            m[8]=.1;Check("skew");m[8]=0;
            m[12]=.5;Check("stale transform");m[12]=.75;
            m[10]=double.NaN;Check("bad origin");m[10]=0;
            line[vertical?8:7]=.12;Check("short line");
        }
    }
}

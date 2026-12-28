using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;

internal static class TaperPlaneCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action action,string code){
            try{action();assert(false,"expected "+code);}
            catch(InvalidDataException e){assert(e.Message.StartsWith(code),code+" actual "+e.Message);}
        }
        BoreGeometry Bore(Side side,double outer=10,double depth=20,double tip=0)=>
            new BoreGeometry{X=75,Y=45,Size=new Spec(Kind.Taper,side,8,outer,depth,tip)};
        LayeredSections Cut(BoreGeometry b,double y=45)=>new LayeredSections(120,20,y,new[]{b});
        LayeredCutLayout[] Plan(LayeredSections cut,double w=420,double h=297)=>
            DrillLayout.Plan(new[]{cut},20,Array.Empty<Footprint>(),w,h,null,.75);
        foreach(bool rear in new[]{false,true})foreach(bool vertical in new[]{false,true}){
            var b=Bore(rear?Side.Rear:Side.Front);
            var cut=LayeredSections.DrillCuts(120,90,20,new[]{b},vertical).Single();
            double length=vertical?90:120,center=vertical?45:75;
            assert(cut.Length==length && cut.Area==length*20-180 && cut.Faces==2 &&
                cut.Targets.Single()==0 && cut.Crossings.Single()==~0,"H08 axial material");
            var band=cut.Voids.Single();
            assert(band.FullTaper(20) && band.Area==180 && band.Left==center-(rear?5:4) &&
                band.Right==center+(rear?5:4) && band.TopLeft==center-(rear?4:5) &&
                band.TopRight==center+(rear?4:5),"H08 tapered flank orientation");
            Face[] Faces(double bottom,double top){
                Face Part(int s){
                    double edge=s<0?0:length;
                    var loop=new[]{new Point(edge,0),new Point(center+s*bottom,0),
                        new Point(center+s*top,20),new Point(edge,20)};
                    return new Face(20*Math.Abs(edge-center)-90,new[]{loop});
                }
                return new[]{Part(-1),Part(1)};
            }
            LayeredHatchCheck.Check(cut,20,Faces(rear?5:4,rear?4:5));
            // Same area as H08, wrong large end or a straight cylinder.
            Reject(()=>LayeredHatchCheck.Check(cut,20,Faces(rear?4:5,rear?5:4)),"G65");
            Reject(()=>LayeredHatchCheck.Check(cut,20,Faces(4.5,4.5)),"G65");
            var plan=Plan(cut).Single();
            assert(plan.Scale==1 && plan.Box.Inside(plan.Center,length+36,56,0) &&
                !plan.Box.Inside(plan.Center,length+36,55,0),"H08 room for both diameter rails");
            assert(Plan(cut,120,120)==null,"H08 reject illegible reduced flank");
        }
        assert(Plan(Cut(Bore(Side.Front,9))).Single().Scale==2,"H08 enlarge narrow taper");
        Reject(()=>Cut(Bore(Side.Front),49.5),"H32");
        Reject(()=>Cut(Bore(Side.Rear),45.1),"H32");
        Reject(()=>Cut(Bore(Side.Front),50),"H32");
        Reject(()=>Cut(Bore(Side.Both)),"H32");
        Reject(()=>Cut(Bore(Side.Rear,8)),"H32");
        Reject(()=>Cut(Bore(Side.Front,10,19)),"H32");
        Reject(()=>Cut(Bore(Side.Rear,10,20,1)),"H32");
        var straight=new BoreGeometry{X=25,Y=45,Size=new Spec(Kind.Through,Side.Both,6,0,0)};
        var mixed=new LayeredSections(120,20,45,new[]{straight,Bore(Side.Front)});
        assert(mixed.Area==2100 && mixed.Faces==3 && mixed.Targets.Single()==1,"H08 sharing through bore plane");
    }
}

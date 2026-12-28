using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static bool LayeredMode(string mode)=>mode=="layered" || mode=="partlayered" || LayeredPairMode(mode);
        static bool LayeredPairMode(string mode)=>mode=="layeredpair" || mode=="partlayeredpair";
        static byte[] LayeredBytes(string path){
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var buffer=new MemoryStream()){input.CopyTo(buffer);return buffer.ToArray();}
        }
        static string LayeredHash(string path){
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
        }
        // Same lower-left fragment anchor as Mark. Rotate each local box before
        // combining it with the other fragments of the same displayed dimension.
        string LayeredAnchor(string view,IDisplayDimension dim){
            var shot=DisplayReader.Read(dim);
            Check(shot.Issues.Count==0 && shot.Text.Count>0,"layeredDisplay"+view);
            var corners=new List<Point>();
            foreach(var f in shot.Text){
                Check(f.Inverted==0 && f.ReferencePosition==1 && Point.Finite(f.RawWidth) && f.RawWidth>0,
                    "layeredAnchor"+view);
                var p=new Point(f.RawPosition[0]*1000,f.RawPosition[1]*1000);
                double cos=Math.Cos(f.RawAngle),sin=Math.Sin(f.RawAngle);
                var u=new Point(cos,sin)*(f.RawWidth*1000);
                var v=new Point(-sin,cos)*(f.RawHeight*1000);
                corners.AddRange(new[]{p,p+u,p+v,p+u+v});
            }
            var text=string.Concat(shot.Text.Select(f=>f.Text)).Replace(" ","").Replace("\u00a0","")
                .Replace(',','.').Replace('º','°').Replace("<MOD-DEG>","°").Replace('−','-');
            Check(Regex.IsMatch(text,@"\A(?:[0-9]+(?:\.[0-9]+)?(?:°|贯穿)?|\([0-9]+(?:\.[0-9]+)?\)|4-R4贯穿)\z"),
                "layeredLabel"+view);
            double x=(corners.Min(c=>c.X)+corners.Max(c=>c.X))/2;
            double y=(corners.Min(c=>c.Y)+corners.Max(c=>c.Y))/2;
            Check(x>0 && x<420 && y>0 && y<297,"layeredTextBounds"+view);
            return string.Format(CultureInfo.InvariantCulture,"{0},{1:F3},{2:F3},{3}",view,x,y,text);
        }
        IView SeedLayered(IModelDoc2 doc,IModelDoc2 part,string format){
            var drawing=(IDrawingDoc)doc;
            var sheet=(ISheet)drawing.GetCurrentSheet();
            sheet.SetTemplateName(format);
            Check(sheet.ReloadTemplate(false)==0,"layeredTemplate");
            var zones=new SheetZones(420,297,10,new[]{new ReservedArea{name="title",x=230,y=10,width=180,height=56}});
            var layout=LayeredSheet.Choose(150,160,16,true,420,297,zones,true,2);
            var names=(string[])part.GetModelViewNames();
            IView Add(int index,Point at){
                var view=drawing.CreateDrawViewFromModelView3(part.GetPathName(),names[index],at.X*.001,at.Y*.001,0);
                Check(view!=null,"layeredSeed");
                view.ScaleDecimal=1;
                return view;
            }
            var main=Add(1,layout.Main);
            PlateViews.ShowSideEdges(Add(4,layout.Side));
            doc.ForceRebuild3(false);
            var bounds=new ViewEnvelope(main);
            var top=Visible(main).Single(e=>{
                if(!((ICurve)e.GetCurve()).IsLine())return false;
                var a=(double[])((IVertex)e.GetStartVertex()).GetPoint();
                var b=(double[])((IVertex)e.GetEndVertex()).GetPoint();
                return new[]{a,b}.All(p=>Math.Abs(p[1]-.160)<1e-8 && Math.Abs(p[2]-.016)<1e-8)
                    && Math.Abs(Math.Abs(a[0]-b[0])-.150)<1e-8;
            });
            doc.ClearSelection2(true);
            Check(main.SelectEntity(top,false) && doc.AddHorizontalDimension2(
                (bounds.Left+bounds.Right)*.0005,(bounds.Top+16)*.001,0)!=null,"layeredSeedWidth");
            doc.ClearSelection2(true);
            return main;
        }

        void CheckLayeredPreview(IModelDoc2 original,string folder,string delivered=null){
            var doc=app.IActiveDoc2;
            Check(doc is IDrawingDoc && !ReferenceEquals(original,doc) &&
                (delivered??Directory.GetFiles(folder,"SWDraft-*.SLDDRW").Single())==doc.GetPathName(),"layeredCopy");
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing,true,true);
            double w=0,h=0;
            ((ISheet)drawing.GetCurrentSheet()).GetSize(ref w,ref h);
            Check(Math.Abs(w-.420)<1e-6 && Math.Abs(h-.297)<1e-6 && views.All.Count==8 &&
                views.Iso!=null && views.Side!=null && views.Back!=null &&
                views.All.All(v=>((IModelDoc2)v.ReferencedDocument).GetPathName()==Path.Combine(folder,"demo.SLDPRT")),
                "layeredViews");
            PlateViews.CheckRearEdges(views.Main);
            Check(new[]{views.Iso,views.Side}.All(v=>v.GetDisplayMode2()==(int)swDisplayMode_e.swHIDDEN_GREYED),"layeredHidden");
            string Number(double value)=>value.ToString("0.######",CultureInfo.InvariantCulture);
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
            void Values(IEnumerable<double> read,double[] expected,string label){
                var actual=read.OrderBy(x=>x).ToArray();
                Check(actual.Length==expected.Length && actual.Zip(expected.OrderBy(x=>x),Near).All(x=>x),label);
            }
            var angles=new List<double>();
            var coords=new List<int>();
            void CheckBase(IView v,double[] linear,double[] angular,double[] x=null,double[] y=null){
                var marks=PlateCoordinates.All(v);
                foreach(var mark in marks){
                    var a=(IAnnotation)mark.GetAnnotation();
                    Check(!a.IsDangling() && !mark.GetOverride() && !mark.IsHoleCallout() &&
                        a.GetAttachedEntities3() is object[] links && links.OfType<IEdge>().Any(),"layeredLinked");
                }
                if(x!=null){
                    for(int axis=0;axis<2;axis++){
                        var rows=PlateCoordinates.Axis(v,axis);
                        Values(rows.Select(d=>d.GetDimension2(0).SystemValue*1000),axis==0?x:y,"layeredAxis"+axis);
                        coords.Add(rows.Count-1);
                    }
                }
                bool Angular(IDisplayDimension d)=>d.Type2==(int)swDimensionType_e.swAngularDimension;
                var degrees=marks.Where(Angular).Select(d=>d.GetDimension2(0).SystemValue*180/Math.PI).ToArray();
                Values(degrees,angular,"layeredAngles");angles.AddRange(degrees);
                bool Radial(IDisplayDimension d)=>d.Type2==(int)swDimensionType_e.swRadialDimension;
                var radial=marks.Where(Radial).ToArray();
                Check(radial.Length==(ReferenceEquals(v,views.Main)?1:0),"layeredRadiusCount");
                foreach(var dim in radial){
                    var annotation=(IAnnotation)dim.GetAnnotation();
                    var edge=(IEdge)((object[])annotation.GetAttachedEntities3()).Single();
                    var curve=(ICurve)edge.GetCurve();
                    var c=(double[])curve.CircleParams;
                    var shot=DisplayReader.Read(dim);
                    string text=string.Concat(shot.Text.Select(t=>t.Text)).Replace(" ","");
                    Check(curve.IsCircle() && Near(Math.Abs(c[0]*1000-75),14) && Near(Math.Abs(c[1]*1000-60),7)
                        && Near(c[2]*1000,16) && Near(c[6]*1000,4) && Near(dim.GetDimension2(0).SystemValue*1000,4)
                        && !dim.ShowParenthesis && shot.Issues.Count==0 && text=="4-R4贯穿","layeredRadiusLink");
                    facts["layeredWindowRadius"]=text;
                }
                var lengths=marks.Where(d=>!Radial(d) && !Angular(d) && d.Type2!=1 && d.Type2!=7 && d.Type2!=8).ToArray();
                Values(lengths.Select(d=>d.GetDimension2(0).SystemValue*1000),linear,"layeredLinear");
                Check(marks.Count==linear.Length+angular.Length+radial.Length+(x?.Length??0)+(y?.Length??0),"layeredCount");
            }
            CheckBase(views.Main,new double[]{150,160,10,10,10,8,10,10,22,36,16,12,24,24,33,22,24,24,22},
                new double[]{30},new double[]{0,13,25,57,63,75,114},new double[]{0,14,49,60,89,100,140});
            CheckBase(views.Back,new double[]{10,10,8,24,24,24},new double[0],new double[]{0,13,113},new double[]{0,60,100});
            CheckBase(views.Side,new double[]{16,8},new double[]{60});
            CheckBase(views.Iso,new double[0],new double[0]);
            if(original is IDrawingDoc source){
                var prior=PlateCoordinates.All(new PlateViews(source).Main).Single();
                var width=PlateCoordinates.All(views.Main).Single(d=>Near(d.GetDimension2(0).SystemValue*1000,150));
                double[] Pos(IDisplayDimension d)=>(double[])((IAnnotation)d.GetAnnotation()).GetPosition();
                Check(Pos(prior).Zip(Pos(width),(a,b)=>Math.Abs(a-b)<1e-7).All(s=>s),"layeredOriginalWidthPosition");
            }
            var sections=views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView)
                .OrderBy(v=>((IDrSection)v.GetSection()).GetLabel(),StringComparer.Ordinal).ToArray();
            Check(sections.Length==4,"layeredFourCuts");
            var labels=new List<string>();var depths=new List<string>();var counts=new List<int>();
            var expectedAreas=new[]{1934.2205450853,2732.5154598998,2057.0495827718,1677.0495827718};
            var body=(IBody2)((object[])((IPartDoc)views.Main.ReferencedDocument).GetBodies2(0,false)).Single();
            var plate=LayeredReader.Read(app,body);
            if(delivered!=null){
                var props=doc.Extension.get_CustomPropertyManager("");
                var status=props.Get6(SectionDesign.Layers,false,out var raw,out var value,out var resolved,out var linked);
                var expected=LayerRecord.Create(plate,views.Main.ReferencedConfiguration,null,60,views.Iso.GetDisplayMode2());
                Check(status==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue &&
                    resolved && !linked && raw==value && value==ScheduleSeal.Digest(expected),"layeredReopenDigest");
                facts["layeredReopenDigest"]="checked";
            }
            var inclined=LayeredLengths.Read(plate).Single(s=>s.Axis=='A' && !s.Back);
            var center=LayeredSlotCenter.Resolve(app,doc,views.Main,plate,inclined,LayeredReader.Bounds(body,-1),false);
            for(int axis=0;axis<2;axis++){
                var mark=PlateCoordinates.Axis(views.Main,axis).Single(d=>Near(d.GetDimension2(0).SystemValue*1000,axis==0?75:100));
                var refs=((IAnnotation)mark.GetAnnotation()).GetAttachedEntities3() as object[];
                Check(refs!=null && center.Attached(refs) && NominalText.Matches(
                    DisplayReader.Read(mark).Text.Select(t=>t.Text).ToArray(),center.Offset(axis)),"layeredCenter"+axis);
            }
            facts["layeredSlotCenter"]="75,100";
            var cuts=LayeredSections.Read(plate);
            for(int i=0;i<4;i++){
                var v=sections[i];
                var label=((IDrSection)v.GetSection()).GetLabel();
                Check(label=="ABCD"[i].ToString() && ReferenceEquals(v.GetBaseView(),views.Main),"layeredParent");
                var faces=((object[])v.GetFaceHatches()).Cast<IFaceHatch>().ToArray();
                Check(Near(faces.Sum(f=>((IFace2)f.Face).GetArea()*1e6),expectedAreas[i]),"layeredSectionArea"+label);
                counts.Add(faces.Length);
                labels.Add(label+":"+String.Join(",",cuts[i].Targets.Select(site=>site+1)));
                var marks=PlateCoordinates.All(v).OrderBy(d=>d.ShowParenthesis).ThenBy(d=>d.GetDimension2(0).SystemValue);
                depths.Add(String.Join(",",marks.Select(d=>{
                    var ann=(IAnnotation)d.GetAnnotation();
                    Check(!ann.IsDangling() && !d.GetOverride() && ann.GetAttachedEntities3() is object[] refs &&
                        refs.Length==2 && refs.All(r=>r is IEdge),"layeredDepthEdges");
                    var text=Number(d.GetDimension2(0).SystemValue*1000);
                    return d.ShowParenthesis?"("+text+")":text;
                })));
            }
            string Scales(IEnumerable<IView> items)=>String.Join(",",items.Select(v=>Number(v.ScaleDecimal)));
            facts["layeredViews"]=views.All.Count.ToString();
            facts["layeredCuts"]=String.Join("|",labels);
            facts["layeredHatches"]=String.Join(",",counts);
            facts["layeredDepths"]=String.Join("|",depths);
            facts["layeredCoordinates"]=String.Join(",",coords);
            facts["layeredAngles"]=String.Join(",",angles.Select(Number));
            facts["layeredScales"]=Scales(new[]{views.Main,views.Side,views.Back,views.Iso})+"|"+Scales(sections);
            facts["layeredAssociations"]="checked";
            if(delivered!=null){
                var rows=new List<string>();
                void Capture(string key,IView view,int expected){
                    var dims=PlateCoordinates.All(view);
                    Check(dims.Count==expected,"layeredDisplayCount"+key);
                    rows.AddRange(dims.Select(d=>LayeredAnchor(key,d)));
                }
                Capture("M",views.Main,35);
                Capture("B",views.Back,12);
                Capture("S",views.Side,3);
                for(int i=0;i<sections.Length;i++)
                    Capture("A"+(i+1),sections[i],i<2?2:3);
                Check(rows.Count==60 && rows.Distinct(StringComparer.Ordinal).Count()==60,"layeredUniqueText");
                facts["layeredText"]=string.Join("|",rows);
                facts["layeredDrawingSha256"]=LayeredHash(delivered);
                facts["layeredPdfSha256"]=LayeredHash(Path.ChangeExtension(delivered,".pdf"));
            }
        }
    }
}

using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        enum Bm02Kind { None, Plain, Tapped, LeftHand, Conflict, Suppressed }
        const string Bm02CutName="BM02_Cut_170_90";
        const int Bm02Config=(int)swInConfigurationOpts_e.swThisConfiguration;

        // TC-ERR-03. The feature must survive save/reopen in the suppressed state.
        // Missing geometry alone would also pass if the third cut had been deleted.
        void CheckBm02Suppressed(IModelDoc2 part){
            Check(part is IPartDoc && part.ConfigurationManager.ActiveConfiguration.Name=="Plate",
                "bm02SuppressedConfig");
            var cut=(IFeature)part.FirstFeature();
            while(cut!=null && cut.Name!=Bm02CutName)cut=(IFeature)cut.GetNextFeature();
            Check(cut!=null,"bm02SuppressedMissing");
            string type=cut.GetTypeName2();
            if(type=="ICE")type=cut.GetTypeName();
            Check(type=="Cut" || type=="CutExtrude","bm02SuppressedType");
            var states=cut.IsSuppressed2(Bm02Config,null) as Array;
            Check(states!=null && states.Rank==1 && states.Length==1 &&
                states.GetValue(states.GetLowerBound(0)) is bool suppressed && suppressed,"bm02SuppressedState");
            var body=((object[])((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false)).Cast<IBody2>().Single();
            var holes=BoreReader.ReadProfiles(body).Select(a=>BoreGeometry.ForCallout(a)).OrderBy(b=>b.X).ToArray();
            Check(holes.Length==2 && holes[0].X==35 && holes[0].Size.Pilot==5 &&
                holes[1].X==90 && holes[1].Size.Pilot==6.8 &&
                holes.All(b=>b.Y==30 && b.Size.Type==BoreGeometry.Kind.Through &&
                    b.Size.Face==BoreGeometry.Side.Both),"bm02SuppressedGeometry");
        }

        void BuildBm02(IModelDoc2 part,string partPath,Bm02Kind kind){
            bool left=kind==Bm02Kind.LeftHand;
            bool tapped=kind==Bm02Kind.Tapped || left,conflict=kind==Bm02Kind.Conflict;
            const string conflictHeader="7|Plate|R1|1";
            const string conflictRecord="T01|35|30|15|front|through|10.2|15|thread|12|1.75|15|6H|D01|0|0|0|-|-|-|-";
            var fixture=Path.GetFileName(Path.GetDirectoryName(partPath));
            bool BlankPath()=>part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) &&
                String.IsNullOrEmpty(part.GetPathName()) && !File.Exists(partPath);
            object[] Bodies()=>((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            IBody2 Body()=>Bodies().Cast<IBody2>().Single();
            Check(BlankPath() && Guid.TryParseExact(fixture,"N",out _) &&
                (Bodies()?.Length??0)==0 && part.SketchManager.ActiveSketch==null,"bm02Blank");
            var config=part.ConfigurationManager.ActiveConfiguration;
            config.Name="Plate";
            Check(config.Name=="Plate","bm02Config");
            var plane=(IFeature)part.FirstFeature();
            while(plane!=null && plane.GetTypeName2()!="RefPlane")plane=(IFeature)plane.GetNextFeature();
            Check(plane!=null && plane.Select2(false,0),"bm02Plane");
            var sm=part.SketchManager;
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null && sm.CreateCornerRectangle(0,0,0,.250,.150,0)!=null,"bm02Rect");
            sm.InsertSketch(true);
            Check(part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.015,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null,"bm02Stock");

            Check(BlankPath() && sm.ActiveSketch==null,"bm02Owner");
            part.ClearSelection2(true);
            IFace2 Front()=>((object[])Body().GetFaces()).Cast<IFace2>().Single(f=>{
                var surface=(ISurface)f.GetSurface();
                return surface.IsPlane() && ((double[])f.Normal)[2]>.999 &&
                    Math.Abs(((double[])surface.PlaneParams)[5]-.015)<1e-8;
            });
            IFeature Cut(bool extra=false){
                // The plain and conflict specimens use an extruded cut without a wizard.
                Check(((IEntity)Front()).Select4(false,null),"bm02Front");
                sm.InsertSketch(true);
                Check(sm.ActiveSketch!=null,"bm02Sketch");
                var math=(IMathUtility)app.GetMathUtility();
                var old=sm.AddToDB;
                try{
                    sm.AddToDB=true;
                    var sites=extra?new[]{(x:170d,y:90d,d:12d)}:conflict?new[]{(x:35d,y:30d,d:20d)}:
                        new[]{(x:35d,y:30d,d:5d),(x:90d,y:30d,d:6.8d)};
                    foreach(var site in sites){
                        var point=(IMathPoint)math.CreatePoint(new[]{site.x*.001,site.y*.001,.015});
                        var p=(double[])((IMathPoint)point.MultiplyTransform(sm.ActiveSketch.ModelToSketchTransform)).ArrayData;
                        Check(Math.Abs(p[2])<1e-8 && sm.CreateCircleByRadius(p[0],p[1],0,site.d*.0005)!=null,
                            "bm02Circle"+site.x);
                    }
                }finally{sm.AddToDB=old;}
                sm.InsertSketch(true);
                var cut=(IFeature)part.FeatureManager.FeatureCut3(true,false,false,(int)swEndConditions_e.swEndCondThroughAll,
                    0,.015,0,false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,
                    0,0,false);
                Check(cut!=null,"bm02Cut");
                return cut;
            }
            void Tap(string size,double x,double pilot){
                string key="bm02"+size;
                // As in H13, attach the exact model point to the selected face.
                // Reacquire the face after each wizard changes the solid.
                part.ClearSelection2(true);
                var selection=(ISelectionMgr)part.SelectionManager;
                Check(BlankPath() && sm.ActiveSketch==null && ((IEntity)Front()).Select4(false,null) &&
                    selection.GetSelectedObjectCount2(-1)==1,key+"Face");
                Check(selection.SetSelectionPoint2(1,-1,x,.030,.015),key+"SetPoint");
                var point=selection.GetSelectionPoint2(1,-1) as double[];
                Check(point!=null && point.Length>=3 && Math.Abs(point[0]-x)<1e-9 &&
                    Math.Abs(point[1]-.030)<1e-9 && Math.Abs(point[2]-.015)<1e-9,key+"Point");
                const int end=(int)swWzdHoleThreadEndCondition_e.swEndThreadTypeTHROUGH_ALL;
                var feature=part.FeatureManager.HoleWizard5((int)swWzdGeneralHoleTypes_e.swWzdTap,
                    (int)swWzdHoleStandards_e.swStandardISO,(int)swWzdHoleStandardFastenerTypes_e.swStandardISOTappedHole,
                    size,(short)1,pilot,.015,-1,.015,-1,-1,-1,-1,-1,
                    (int)swWzdHoleCosmeticThreadTypes_e.swCosmeticThreadWithoutCallout,
                    end,-1,-1,-1,-1,"6H",false,true,true,false,false,false);
                Check(feature!=null,key+"Create");
                var data=feature.GetDefinition() as IWizardHoleFeatureData2;
                Check(data!=null && data.Type==(int)swWzdHoleTypes_e.swTapThruCosmeticThread &&
                    data.ThreadEndCondition==end && Math.Abs(data.ThruTapDrillDiameter-pilot)<1e-8 &&
                    (data.ThreadDepth==0 || Math.Abs(data.ThreadDepth-.015)<1e-8),key+"Through");
                part.ClearSelection2(true);
                part.ForceRebuild3(false);
            }
            BoreGeometry[] Read()=>BoreReader.ReadProfiles(Body()).Select(a=>BoreGeometry.ForCallout(a))
                .OrderBy(b=>b.X).ToArray();
            if(tapped){
                if(left)Tap("M10",.035,.0085);
                else Tap("M6",.035,.005);
                Tap("M8",.090,.0068);
            }else{
                Cut();
                if(conflict)part.ForceRebuild3(false);
                if(kind==Bm02Kind.Suppressed){
                    part.ClearSelection2(true);
                    part.ForceRebuild3(false);
                    Check(BlankPath() && sm.ActiveSketch==null && Read().Length==2,"bm02BeforeExtra");
                    var extra=Cut(true);
                    extra.Name=Bm02CutName;
                    part.ClearSelection2(true);
                    part.ForceRebuild3(false);
                    var active=Read();
                    Check(extra.Name==Bm02CutName && active.Length==3 && active[2].X==170 && active[2].Y==90 &&
                        active[2].Size.Pilot==12 && active[2].Size.Type==BoreGeometry.Kind.Through,"bm02ExtraActive");
                    Check(extra.SetSuppression2((int)swFeatureSuppressionAction_e.swSuppressFeature,Bm02Config,null),
                        "bm02SuppressCut");
                }
            }
            if(tapped || conflict){
                // The nominal and pitch are explicit design inputs, never inferred from a pilot.
                var holes=Read();
                var edges=((object[])Body().GetEdges()).Cast<IEdge>().ToArray();
                var props=part.Extension.get_CustomPropertyManager("Plate");
                void Add(string key,string value){
                    Check(props.Add3(key,(int)swCustomInfoType_e.swCustomInfoText,value,0)==0,"bm02"+key);
                }
                if(conflict){
                    Add("SWP_Holes",conflictHeader);
                    Add("SWP_Hole_1",conflictRecord);
                }else if(left){
                    // TC-TAP-05. Handedness is supplied by the design, not the pilot or a feature name.
                    Add("SWP_Holes","8|Plate|R1|2");
                    Add("SWP_Hole_1","T01|35|30|15|front|through|8.5|15|thread|10|1.5|15|6H|D01|0|0|0|-|-|-|-|LH");
                    Add("SWP_Hole_2","T02|90|30|15|front|through|6.8|15|thread|8|1.25|15|6H|D02|0|0|0|-|-|-|-|RH");
                }else{
                    Add("SWP_Holes","7|Plate|R1|2");
                    Add("SWP_Hole_1","T01|35|30|15|front|through|5|15|thread|6|1|15|6H|D01|0|0|0|-|-|-|-");
                    Add("SWP_Hole_2","T02|90|30|15|front|through|6.8|15|thread|8|1.25|15|6H|D02|0|0|0|-|-|-|-");
                }
                Check(holes.Length==(conflict?1:2),"bm02DesignCount");
                for(int i=0;i<holes.Length;i++){
                    string id=i==0?"T01":"T02";
                    var rim=edges.Single(e=>BoreNotes.IsOpening(e,holes[i],15));
                    Check(((IPartDoc)part).SetEntityName(rim,id),"bm02Rim"+id);
                }
            }
            part.ForceRebuild3(false);
            part.ClearSelection2(true);
            if(kind==Bm02Kind.Suppressed)CheckBm02Suppressed(part);
            Check(BlankPath() && sm.ActiveSketch==null,"bm02BeforeSave");
            Save(part,partPath);

            var body=Body();
            Check(LayeredReader.Bounds(body,-1).Select(BoreGeometry.Mm).SequenceEqual(new[]{0d,0d,0d}) &&
                LayeredReader.Bounds(body,1).Select(BoreGeometry.Mm).SequenceEqual(new[]{250d,150d,15d}),"bm02Bounds");
            var bores=Read();
            if(conflict){
                // TC-ERR-02. Verify the independently valid inputs. Only the installed
                // command is allowed to compare the schedule to this solid and reject it.
                var edge=((IPartDoc)part).GetEntityByName("T01",(int)swSelectType_e.swSelEDGES) as IEdge;
                Check(bores.Length==1 && bores[0].X==35 && bores[0].Y==30 && bores[0].Size.Pilot==20 &&
                    bores[0].Size.Type==BoreGeometry.Kind.Through && bores[0].Size.Face==BoreGeometry.Side.Both &&
                    edge!=null && BoreNotes.IsOpening(edge,bores[0],15),"bm02ConflictGeometry");
                var props=part.Extension.get_CustomPropertyManager("Plate");
                int CountFields(ICustomPropertyManager manager){
                    var names=manager.GetNames() as object[];
                    Check(names!=null || manager.Count==0,"bm02ConflictNames");
                    return (names??Array.Empty<object>()).Cast<string>().Count(n=>
                        n.Equals("SWP_Holes",StringComparison.OrdinalIgnoreCase) ||
                        n.StartsWith("SWP_Hole_",StringComparison.OrdinalIgnoreCase));
                }
                Check(CountFields(props)==2 && CountFields(part.Extension.get_CustomPropertyManager(""))==0,
                    "bm02ConflictFields");
                string Field(string key){
                    int status=props.Get6(key,false,out var raw,out var value,out var resolved,out var linked);
                    Check(status==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue &&
                        resolved && !linked && value==raw && value==(key=="SWP_Holes"?conflictHeader:conflictRecord),
                        "bm02Conflict"+key);
                    return value;
                }
                var record=HoleSchedule.Read(Field,"Plate",1).Single();
                Check(record.Site.Id=="T01" && record.Site.X==35 && record.Site.Y==30 &&
                    record.Site.Profile.Through && record.Site.Profile.Walls.Single().A==10.2 &&
                    record.Basis=="D01" && record.Purpose==HoleDesign.Use.Thread && record.Nominal==12 &&
                    record.Pitch==1.75 && record.ThreadDepth==15 && record.Tolerance=="6H","bm02ConflictDesign");
            }else{
                var stamp=ModelHoleSchedule.Bind(part,"Plate",bores,null,out var linked);
                Check(bores.Length==2 && bores[0].X==35 && bores[0].Size.Pilot==(left?8.5:5) &&
                    bores[1].X==90 && bores[1].Size.Pilot==6.8 &&
                    bores.All(b=>b.Y==30 && b.Size.Type==BoreGeometry.Kind.Through &&
                        b.Size.Face==BoreGeometry.Side.Both),"bm02Geometry");
                if(tapped){
                    // Bind independently checks the wizard owning each measured wall.
                    Check(stamp!=null && linked?.Length==2 && linked[0].Site.Id=="T01" && linked[1].Site.Id=="T02" &&
                        bores.All(b=>BoreGeometry.BoundTap(b.Size) && b.Size.ThreadDepth==15) &&
                        linked[0].LeftHand==left && !linked[1].LeftHand &&
                        bores[0].Size.LeftHand==left && !bores[1].Size.LeftHand &&
                        bores[0].Size.Nominal==(left?10:6) && bores[0].Size.Pitch==(left?1.5:1) && bores[0].Size.Basis=="D01" &&
                        bores[1].Size.Nominal==8 && bores[1].Size.Pitch==1.25 && bores[1].Size.Basis=="D02","bm02Tapped");
                }else Check(stamp==null && linked==null && bores.All(b=>b.Size.Purpose==HoleDesign.Use.Plain &&
                    String.IsNullOrEmpty(b.Size.Basis)),"bm02Plain");
            }
            Check(ReferenceEquals(app.IActiveDoc2,part) && !part.GetSaveFlag() && part.GetPathName()==partPath &&
                part.ConfigurationManager.ActiveConfiguration.Name=="Plate","bm02Saved");
            facts["fixtureId"]=fixture;
            facts["partHash"]=LayeredHash(partPath);
            if(conflict)facts["bm02ConflictInput"]="35/30/20/M12";
            else facts["bm02Bound"]=left?"tap-lh-through-2":tapped?"tap-through-2":"plain-through-2";
            if(kind==Bm02Kind.Suppressed)facts["bm02Suppressed"]="170/90/12";
        }
    }
}

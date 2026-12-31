using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        enum Bm02Kind { None, Plain, Tapped, LeftHand, Fine, Depth, Thin, Compound, Conflict, Suppressed }
        static double Bm02Stock(Bm02Kind kind)=>kind==Bm02Kind.Depth?25:kind==Bm02Kind.Thin?10:15;
        const string Bm02CutName="BM02_Cut_170_90";
        const int Bm02Config=(int)swInConfigurationOpts_e.swThisConfiguration;

        // Explicit fixture expectations in X order, independent of the schedule readback.
        static (string size,double pilot,double nominal,double pitch)[] Bm02Taps(Bm02Kind kind){
            switch(kind){
                case Bm02Kind.Compound:return new[]{("M6",5d,6d,1d),("M6",5d,6d,1d)};
                case Bm02Kind.Thin:
                case Bm02Kind.Tapped:return new[]{("M6",5d,6d,1d),("M8",6.8,8d,1.25)};
                case Bm02Kind.LeftHand:return new[]{("M10",8.5,10d,1.5),("M8",6.8,8d,1.25)};
                case Bm02Kind.Depth:return new[]{("M8",6.8,8d,1.25),("M8",6.8,8d,1.25)};
                case Bm02Kind.Fine:return new[]{("M10X1.25",8.8,10d,1.25),("M12X1.5",10.5,12d,1.5)};
                default:return null;
            }
        }

        static string Bm02PitchMark(string text)=>text?.Replace('x','X').Replace('×','X');

        IWizardHoleFeatureData2 Bm02WizardAt(IModelDoc2 part,int i,string phase,out double measured){
            string id=i==0?"T01":"T02",key=phase+id;
            var edge=((IPartDoc)part).GetEntityByName(id,(int)swSelectType_e.swSelEDGES) as IEdge;
            Check(edge!=null,key+"Edge");
            var adjacent=edge.GetTwoAdjacentFaces2() as object[];
            Check(adjacent?.Length==2,key+"Faces");
            var wall=adjacent.OfType<IFace2>().SingleOrDefault(f=>((ISurface)f.GetSurface()).IsCylinder());
            Check(wall!=null,key+"Wall");
            var axis=((ISurface)wall.GetSurface()).CylinderParams as double[];
            Check(axis!=null && axis.Length>=7 && BoreGeometry.Mm(axis[0])==(i==0?35:90) &&
                BoreGeometry.Mm(axis[1])==30 && Math.Abs(Math.Abs(axis[5])-1)<1e-8,key+"Axis");
            measured=BoreGeometry.Mm(2*axis[6]);
            var feature=wall.GetFeature() as IFeature;
            return feature?.GetDefinition() as IWizardHoleFeatureData2;
        }

        // TC-TAP-05 requires a native fine size, even if an explicit schedule
        // could otherwise supplement a Wizard that returns only the nominal.
        void CheckBm02Fine(IModelDoc2 part,string phase){
            var taps=Bm02Taps(Bm02Kind.Fine);
            for(int i=0;i<taps.Length;i++){
                string key=phase+(i==0?"T01":"T02");
                var data=Bm02WizardAt(part,i,phase,out var measured);
                Check(data!=null && data.Type==(int)swWzdHoleTypes_e.swTapThruCosmeticThread &&
                    data.ThreadEndCondition==(int)swWzdHoleThreadEndCondition_e.swEndThreadTypeTHROUGH_ALL &&
                    (data.ThreadDepth==0 || Math.Abs(data.ThreadDepth-.015)<1e-8),key+"Wizard");
                double drill=BoreGeometry.Mm(data.ThruTapDrillDiameter);
                if(measured!=taps[i].pilot || drill!=taps[i].pilot){
                    facts["bm02PilotMm"]=FormattableString.Invariant($"{measured:0.######}");
                    facts["bm02WizardPilotMm"]=FormattableString.Invariant($"{drill:0.######}");
                    Check(false,key+"Pilot");
                }
                Check(Bm02PitchMark(data.FastenerSize)==taps[i].size,key+"Size");
            }
        }

        // TC-TAP-03. Keep a blind Wizard in the saved model. A normal
        // through tap, even with an identical silhouette, is not this test.
        void CheckBm02Thin(IModelDoc2 part,string phase){
            var data=Bm02WizardAt(part,1,phase,out var measured);
            Check(data!=null && data.Type==(int)swWzdHoleTypes_e.swTapBlindCosmeticThread &&
                data.FastenerSize=="M8" && data.ThreadClass=="6H" && measured==6.8 &&
                data.ThreadEndCondition==(int)swWzdHoleThreadEndCondition_e.swEndThreadTypeBLIND &&
                BoreGeometry.Mm(data.TapDrillDiameter)==6.8,phase+"ThinWizard");
            double thread=BoreGeometry.Mm(data.ThreadDepth),pilot=BoreGeometry.Mm(data.TapDrillDepth);
            facts["bm02ThinWizard"]=FormattableString.Invariant($"M8:blind:{thread:0.######}/{pilot:0.######}");
            facts["bm02ThinThreadMm"]=(data.ThreadDepth*1000).ToString("R",System.Globalization.CultureInfo.InvariantCulture);
            Check(thread==10 && pilot==15,phase+"ThinDepth");
            var body=((object[])((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false)).Cast<IBody2>().Single();
            var axis=BoreReader.ReadProfiles(body).Single(a=>a.X==90 && a.Y==30);
            var hole=axis.Profile;
            Check(hole.Through && hole.Type==HoleProfile.Shape.Straight && hole.Depth==10 &&
                hole.Thickness==10 && hole.Remaining==0 && hole.Walls.Single().A==6.8 &&
                hole.TipAngle==0,phase+"ThinProfile");
        }

        // TC-TAP-02. The 20 mm straight drill wall excludes the 118 degree point.
        // Verify both ends from the active solid again after drawing delivery.
        void CheckBm02Depth(IModelDoc2 part,string phase){
            Check(part is IPartDoc && part.ConfigurationManager.ActiveConfiguration.Name=="Plate",phase+"DepthConfig");
            var body=((object[])((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false)).Cast<IBody2>().Single();
            Check(LayeredReader.Bounds(body,-1).Select(BoreGeometry.Mm).SequenceEqual(new[]{0d,0d,0d}) &&
                LayeredReader.Bounds(body,1).Select(BoreGeometry.Mm).SequenceEqual(new[]{250d,150d,25d}),phase+"DepthStock");
            var axes=BoreReader.ReadProfiles(body).OrderBy(a=>a.X).ToArray();
            Check(axes.Length==2 && axes[0].X==35 && axes[1].X==90 && axes.All(a=>a.Y==30 &&
                a.Profile.Type==HoleProfile.Shape.Straight && !a.Profile.Rear && a.Profile.Thickness==25 &&
                a.Profile.Walls.Single().A==6.8),phase+"DepthAxes");
            var blind=axes[1].Profile;
            double tip=3.4/Math.Tan(59*Math.PI/180);
            Check(axes[0].Profile.Through && axes[0].Profile.Depth==25 && !blind.Through && blind.Depth==20 &&
                Math.Abs(blind.TipAngle-118)<.0001 && Math.Abs(blind.Remaining-(5-tip))<1e-6,phase+"DepthProfile");
            var bores=axes.Select(a=>BoreGeometry.ForCallout(a,true)).ToArray();
            var stamp=ModelHoleSchedule.Bind(part,"Plate",bores,null,out var records);
            Check(stamp!=null && stamp.Split('\n').Contains("SWP_Holes=7|Plate|R1|2") &&
                records?.Length==2,phase+"DepthSchedule");
            var rows=BoreSectionAudit.Check(axes,bores,stamp,"Plate",25).OrderBy(r=>r.X).ToArray();
            for(int i=0;i<2;i++){
                bool thru=i==0;
                string id=thru?"T01":"T02",key=phase+id;
                var size=bores[i].Size;
                Check(records[i].Site.Id==id && rows[i].Id==id && rows[i].Segments.Length==(thru?1:2) &&
                    size.Face==(thru?BoreGeometry.Side.Both:BoreGeometry.Side.Front) &&
                    size.Type==(thru?BoreGeometry.Kind.Through:BoreGeometry.Kind.Blind) &&
                    BoreGeometry.BoundTap(size) && size.Stock==25 && size.Nominal==8 && size.Pitch==1.25 &&
                    !size.LeftHand && size.Basis==(thru?"D01":"D02") && size.ThreadDepth==(thru?25:16) &&
                    size.TipAngle==(thru?0:118),key+"Design");
                var data=Bm02WizardAt(part,i,phase,out var measured);
                Check(data!=null && measured==6.8 && data.FastenerSize=="M8" && data.ThreadClass=="6H" &&
                    data.Type==(int)(thru?swWzdHoleTypes_e.swTapThruCosmeticThread:swWzdHoleTypes_e.swTapBlindCosmeticThread) &&
                    data.ThreadEndCondition==(int)(thru?swWzdHoleThreadEndCondition_e.swEndThreadTypeTHROUGH_ALL:
                        swWzdHoleThreadEndCondition_e.swEndThreadTypeBLIND),key+"Wizard");
                Check(BoreGeometry.Mm(thru?data.ThruTapDrillDiameter:data.TapDrillDiameter)==6.8 &&
                    (thru && data.ThreadDepth==0 || BoreGeometry.Mm(data.ThreadDepth)==size.ThreadDepth),key+"Depth");
            }
        }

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
            var taps=Bm02Taps(kind);
            bool left=kind==Bm02Kind.LeftHand,fine=kind==Bm02Kind.Fine;
            bool tapped=taps!=null,conflict=kind==Bm02Kind.Conflict,depth=kind==Bm02Kind.Depth;
            bool thin=kind==Bm02Kind.Thin,compound=kind==Bm02Kind.Compound;
            double stock=Bm02Stock(kind),z=stock*.001;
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
            Check(part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,z,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null,"bm02Stock");

            Check(BlankPath() && sm.ActiveSketch==null,"bm02Owner");
            part.ClearSelection2(true);
            IFace2 Front()=>((object[])Body().GetFaces()).Cast<IFace2>().Single(f=>{
                var surface=(ISurface)f.GetSurface();
                return surface.IsPlane() && ((double[])f.Normal)[2]>.999 &&
                    Math.Abs(((double[])surface.PlaneParams)[5]-z)<1e-8;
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
                        var point=(IMathPoint)math.CreatePoint(new[]{site.x*.001,site.y*.001,z});
                        var p=(double[])((IMathPoint)point.MultiplyTransform(sm.ActiveSketch.ModelToSketchTransform)).ArrayData;
                        Check(Math.Abs(p[2])<1e-8 && sm.CreateCircleByRadius(p[0],p[1],0,site.d*.0005)!=null,
                            "bm02Circle"+site.x);
                    }
                }finally{sm.AddToDB=old;}
                sm.InsertSketch(true);
                var cut=(IFeature)part.FeatureManager.FeatureCut3(true,false,false,(int)swEndConditions_e.swEndCondThroughAll,
                    0,z,0,false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,
                    0,0,false);
                Check(cut!=null,"bm02Cut");
                return cut;
            }
            void Tap(string size,double x,double pilot,bool blind=false){
                string key=depth?(blind?"bm02T02":"bm02T01"):"bm02"+size;
                // As in H13, attach the exact model point to the selected face.
                // Reacquire the face after each wizard changes the solid.
                part.ClearSelection2(true);
                var selection=(ISelectionMgr)part.SelectionManager;
                Check(BlankPath() && sm.ActiveSketch==null && ((IEntity)Front()).Select4(false,null) &&
                    selection.GetSelectedObjectCount2(-1)==1,key+"Face");
                Check(selection.SetSelectionPoint2(1,-1,x,.030,z),key+"SetPoint");
                var point=selection.GetSelectionPoint2(1,-1) as double[];
                Check(point!=null && point.Length>=3 && Math.Abs(point[0]-x)<1e-9 &&
                    Math.Abs(point[1]-.030)<1e-9 && Math.Abs(point[2]-z)<1e-9,key+"Point");
                int end=(int)(blind?swWzdHoleThreadEndCondition_e.swEndThreadTypeBLIND:
                    swWzdHoleThreadEndCondition_e.swEndThreadTypeTHROUGH_ALL);
                facts["stage"]=key+"Create";
                // TC-TAP-03 deliberately requests a 15 mm blind tap and drill on
                // 10 mm stock. Record requested and persisted values separately.
                double pilotDepth=blind?(thin?.015:.020):z,threadDepth=blind?(thin?.015:.016):z;
                if(thin && blind)facts["bm02ThinInput"]=FormattableString.Invariant($"M8:blind:{pilotDepth*1000:0.######}/{threadDepth*1000:0.######}");
                var feature=part.FeatureManager.HoleWizard5((int)swWzdGeneralHoleTypes_e.swWzdTap,
                    (int)swWzdHoleStandards_e.swStandardISO,(int)swWzdHoleStandardFastenerTypes_e.swStandardISOTappedHole,
                    size,(short)(blind?0:1),pilot,pilotDepth,-1,threadDepth,-1,-1,-1,-1,blind?118*Math.PI/180:-1,
                    (int)swWzdHoleCosmeticThreadTypes_e.swCosmeticThreadWithoutCallout,
                    end,-1,-1,-1,-1,"6H",false,true,true,false,false,false);
                Check(feature!=null,key+"Create");
                // Fine and mixed-depth taps are audited directly on the rebuilt, named walls.
                if(!fine && !depth && !blind){
                    var data=feature.GetDefinition() as IWizardHoleFeatureData2;
                    Check(data!=null && data.Type==(int)swWzdHoleTypes_e.swTapThruCosmeticThread &&
                        data.ThreadEndCondition==end && Math.Abs(data.ThruTapDrillDiameter-pilot)<1e-8 &&
                        (data.ThreadDepth==0 || Math.Abs(data.ThreadDepth-z)<1e-8),key+"Through");
                }
                part.ClearSelection2(true);
                facts["stage"]=key+"Rebuild";
                part.ForceRebuild3(false);
            }
            BoreGeometry[] Read()=>BoreReader.ReadProfiles(Body()).Select(a=>BoreGeometry.ForCallout(a,depth || compound))
                .OrderBy(b=>b.X).ToArray();
            if(tapped){
                Tap(taps[0].size,.035,taps[0].pilot*.001);
                Tap(taps[1].size,.090,taps[1].pilot*.001,depth || thin);
                if(compound){
                    try{BuildCompoundEntries(part);}
                    catch(Exception ex) when(ex is InvalidDataException || ex is InvalidOperationException){
                        // Preserve only our own failed, unedited test fixture. The normal
                        // finalizer still checks path, ownership, clean state and hash.
                        if(IsWindowEnabled(new IntPtr(((IFrame)app.Frame()).GetHWndx64())) &&
                           BlankPath() && app.GetDocumentCount()==1 && sm.ActiveSketch==null &&
                           part.ConfigurationManager.ActiveConfiguration.Name=="Plate"){
                            var failedStage=facts["stage"];
                            Save(part,partPath);
                            facts["fixtureId"]=fixture;
                            facts["partHash"]=LayeredHash(partPath);
                            facts["stage"]=failedStage;
                        }
                        throw;
                    }
                }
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
                }else if(depth){
                    Add("SWP_Holes","7|Plate|R1|2");
                    Add("SWP_Hole_1","T01|35|30|25|front|through|6.8|25|thread|8|1.25|25|6H|D01|0|0|0|-|-|-|-");
                    Add("SWP_Hole_2","T02|90|30|25|front|blind|6.8|20|thread|8|1.25|16|6H|D02|118|0|0|-|-|-|-");
                }else if(compound){
                    Add("SWP_Holes","9|Plate|R1|2");
                    Add("SWP_Hole_1","T01|35|30|15|front|through|5|15|thread|6|1|14|6H|D01|0|7|90|-|-|-|-|RH|chamfer");
                    Add("SWP_Hole_2","T02|90|30|15|front|through|5|15|thread|6|1|10|6H|D02|0|0|0|-|-|-|10@5|RH|protective");
                }else if(thin){
                    Add("SWP_Holes","7|Plate|R1|2");
                    Add("SWP_Hole_1","T01|35|30|10|front|through|5|10|thread|6|1|10|6H|D01|0|0|0|-|-|-|-");
                    Add("SWP_Hole_2","T02|90|30|10|front|through|6.8|10|thread|8|1.25|10|6H|D02|0|0|0|-|-|-|-");
                }else if(fine){
                    Add("SWP_Holes","7|Plate|R1|2");
                    Add("SWP_Hole_1","T01|35|30|15|front|through|8.8|15|thread|10|1.25|15|6H|D01|0|0|0|-|-|-|-");
                    Add("SWP_Hole_2","T02|90|30|15|front|through|10.5|15|thread|12|1.5|15|6H|D02|0|0|0|-|-|-|-");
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
                    var rim=edges.Single(e=>BoreNotes.IsOpening(e,holes[i],stock));
                    Check(((IPartDoc)part).SetEntityName(rim,id),"bm02Rim"+id);
                }
            }
            part.ForceRebuild3(false);
            part.ClearSelection2(true);
            if(kind==Bm02Kind.Suppressed)CheckBm02Suppressed(part);
            Check(BlankPath() && sm.ActiveSketch==null,"bm02BeforeSave");
            Save(part,partPath);

            // Establish ownership after the save, before any readback assertion
            // can fail. The finalizer still requires a clean, sole active model
            // at this exact path with the same content hash.
            Check(ReferenceEquals(app.IActiveDoc2,part) && !part.GetSaveFlag() &&
                part.GetPathName()==partPath && part.ConfigurationManager.ActiveConfiguration.Name=="Plate","bm02Saved");
            facts["fixtureId"]=fixture;
            facts["partHash"]=LayeredHash(partPath);
            var body=Body();
            Check(LayeredReader.Bounds(body,-1).Select(BoreGeometry.Mm).SequenceEqual(new[]{0d,0d,0d}) &&
                LayeredReader.Bounds(body,1).Select(BoreGeometry.Mm).SequenceEqual(new[]{250d,150d,stock}),"bm02Bounds");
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
            }else if(compound){
                facts["stage"]="bm02CompoundBind";
                var stamp=ModelHoleSchedule.Bind(part,"Plate",bores,null,out var records);
                var axes=BoreReader.ReadProfiles(body);
                var rows=BoreSectionAudit.Check(axes,bores,stamp,"Plate",15);
                Check(records.Length==2 && rows.All(row=>row.Through && row.Segments.Length==2 &&
                    row.Remaining==0 && row.Face==BoreGeometry.Side.Front) &&
                    bores.All(b=>BoreGeometry.BoundCompound(b.Size)) &&
                    bores[0].Size.EntryKind==HoleDesign.Entry.Chamfer && bores[0].Size.ThreadDepth==14 &&
                    bores[1].Size.EntryKind==HoleDesign.Entry.Protective && bores[1].Size.ThreadDepth==10,
                    "bm02CompoundBound");
            }else if(depth){
                CheckBm02Depth(part,"bm02Built");
            }else{
                if(fine)CheckBm02Fine(part,"bm02Built");
                if(thin)CheckBm02Thin(part,"bm02Built");
                facts["stage"]="bm02BuiltSchedule";
                string stamp;
                HoleDesign.Record[] linked;
                try{
                    stamp=ModelHoleSchedule.Bind(part,"Plate",bores,null,out linked);
                }catch(InvalidDataException ex) when(thin && ex.Message.StartsWith("H43 ",StringComparison.Ordinal)){
                    // Only expose the synthetic site ID and a fixed reason code.
                    var site=ex.Message.Split(' ')[1];
                    if(site=="T01" || site=="T02")facts["bm02RejectedSite"]=site;
                    facts["bm02Rejection"]=ex.Message.Contains("超出板厚")?"overrun":
                        ex.Message.Contains("贯穿状态")?"through":ex.Message.Contains("有效螺纹深度")?"thread-depth":"other";
                    throw;
                }
                Check(bores.Length==2 && bores[0].X==35 && bores[0].Size.Pilot==(taps?[0].pilot??5) &&
                    bores[1].X==90 && bores[1].Size.Pilot==(taps?[1].pilot??6.8) &&
                    bores.All(b=>b.Y==30 && b.Size.Type==BoreGeometry.Kind.Through &&
                        b.Size.Face==BoreGeometry.Side.Both),"bm02Geometry");
                if(tapped){
                    // Bind independently checks the wizard owning each measured wall.
                    Check(stamp!=null && linked?.Length==2 && linked[0].Site.Id=="T01" && linked[1].Site.Id=="T02" &&
                        bores.All(b=>BoreGeometry.BoundTap(b.Size) && b.Size.ThreadDepth==stock) &&
                        linked[0].LeftHand==left && !linked[1].LeftHand &&
                        bores[0].Size.LeftHand==left && !bores[1].Size.LeftHand &&
                        bores[0].Size.Nominal==taps[0].nominal && bores[0].Size.Pitch==taps[0].pitch && bores[0].Size.Basis=="D01" &&
                        bores[1].Size.Nominal==taps[1].nominal && bores[1].Size.Pitch==taps[1].pitch && bores[1].Size.Basis=="D02","bm02Tapped");
                }else Check(stamp==null && linked==null && bores.All(b=>b.Size.Purpose==HoleDesign.Use.Plain &&
                    String.IsNullOrEmpty(b.Size.Basis)),"bm02Plain");
            }
            Check(ReferenceEquals(app.IActiveDoc2,part) && !part.GetSaveFlag() && part.GetPathName()==partPath &&
                part.ConfigurationManager.ActiveConfiguration.Name=="Plate" &&
                LayeredHash(partPath)==facts["partHash"],"bm02Audited");
            if(conflict)facts["bm02ConflictInput"]="35/30/20/M12";
            else if(compound)facts["bm02Bound"]="tap-compound-2";
            else if(depth)facts["bm02Bound"]="tap-depth-2";
            else facts["bm02Bound"]=fine?"tap-fine-through-2":left?"tap-lh-through-2":tapped?"tap-through-2":"plain-through-2";
            if(kind==Bm02Kind.Suppressed)facts["bm02Suppressed"]="170/90/12";
        }
    }
}

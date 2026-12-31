using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SWOffline.Layout {
    // Literal configuration properties only. The CAD adapter must independently
    // resolve each named rim and compare the resulting sites with this schedule.
    internal static class HoleSchedule {
        static void Require(bool ok,string property,string reason){
            if(!ok)throw new InvalidDataException("H20 "+property+" "+reason);
        }
        static string[] Fields(Func<string,string> get,string key,int length){
            string value;
            try{value=get(key);}
            catch(Exception e){throw new InvalidDataException("H20 "+key+" 无法读取配置属性。",e);}
            Require(!String.IsNullOrWhiteSpace(value) && !value.Any(Char.IsControl),key,"缺少有效设计记录。");
            var fields=value.Split('|');
            Require(fields.Length==length && fields.All(s=>s==s.Trim()),key,"字段数或空格不符合要求。");
            return fields;
        }
        static double Number(string key,string text){
            // The model reader preserves six decimal places in millimetres.
            Require(Regex.IsMatch(text,@"\A-?[0-9]+(?:\.[0-9]{1,6})?\z"),key,"尺寸和角度必须为十进制数。");
            double result;
            Require(Double.TryParse(text,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,out result) && Point.Finite(result),key,"尺寸超出范围。");
            return result;
        }
        static HoleProfile.Section[] Shoulder(string key,string text,double thickness,double pilot,double depth,
                double tipAngle,bool back,out double shoulderAngle){
            var fields=text.Split('@');
            Require(fields.Length==3,key,"锥底台肩须填写大径、入口直段深度和台肩夹角。");
            double large=Number(key,fields[0]),land=Number(key,fields[1]);
            shoulderAngle=Number(key,fields[2]);
            Require(large>pilot && land>0 && land<depth && shoulderAngle>0 && shoulderAngle<180 &&
                tipAngle>0 && tipAngle<180,key,"锥底台肩的大径、直段深度、台肩夹角或末端钻尖角不符。");
            // Both straight depths are measured from the same machining face.
            double transition=land+(large-pilot)/(2*Math.Tan(shoulderAngle*Math.PI/360));
            double apex=depth+pilot/(2*Math.Tan(tipAngle*Math.PI/360));
            Require(transition>land && transition<depth && apex>depth && apex<thickness,key,
                "台肩过渡与小径直段冲突，或钻尖超出板厚。");
            var chain=new[]{
                new HoleProfile.Section(0,land,large,large),
                new HoleProfile.Section(land,transition,large,pilot),
                new HoleProfile.Section(transition,depth,pilot,pilot),
                new HoleProfile.Section(depth,apex,pilot,0)
            };
            return back?chain.Reverse().Select(s=>new HoleProfile.Section(thickness-s.End,thickness-s.Start,s.B,s.A)).ToArray():chain;
        }
        static HoleProfile.Section Taper(string key,string text,double thickness,double small,bool back){
            var pair=text.Split('@');
            Require(pair.Length==2,key,"贯穿锥孔须提供大端直径和锥度分母。");
            double large=Number(key,pair[0]),denominator=Number(key,pair[1]);
            Require(large>small && denominator>0,key,"锥孔大端须大于小端，锥度分母须为正。");
            // The design specifies 1:n by diameter change, not radial change.
            // Check the design decimals before reducing the cone to two rims.
            try{
                Require(((decimal)large-(decimal)small)*(decimal)denominator==(decimal)thickness,
                    key,"贯穿锥孔两端直径、板厚与锥度不一致。");
            }catch(OverflowException e){throw new InvalidDataException("H20 "+key+" 锥孔数据超出范围。",e);}
            return back?new HoleProfile.Section(0,thickness,small,large)
                       :new HoleProfile.Section(0,thickness,large,small);
        }
        static HoleProfile.Section[] Steps(string key,string text,double thickness,double pilot,bool back,bool counter){
            var items=text.Split('/');
            if(counter)Require(items.Length==1,key,"圆柱沉孔只允许一级台肩。");
            else Require(items.Length>=2,key,"多级阶梯孔至少需要两级台肩。");
            var sections=new HoleProfile.Section[items.Length+1];
            double priorDepth=0,priorDiameter=double.PositiveInfinity;
            for(int i=0;i<=items.Length;i++){
                double diameter=pilot,depth=thickness;
                if(i<items.Length){
                    var pair=items[i].Split('@');
                    Require(pair.Length==2,key,"每级台肩须提供直径和距加工面的累计深度。");
                    diameter=Number(key,pair[0]);
                    depth=Number(key,pair[1]);
                    Require(diameter<priorDiameter && diameter>pilot && depth>priorDepth && depth<thickness,
                        key,"台肩直径须递减至贯穿孔，累计深度须递增且小于板厚。");
                }
                // The input is ordered from the machining face. Store all
                // sections in model front-to-back order for HoleProfile.
                sections[back?items.Length-i:i]=back?
                    new HoleProfile.Section(thickness-depth,thickness-priorDepth,diameter,diameter):
                    new HoleProfile.Section(priorDepth,depth,diameter,diameter);
                priorDepth=depth;priorDiameter=diameter;
            }
            return sections;
        }
        internal static HoleDesign.Record[] Read(Func<string,string> get,string config,int count){
            const string header="SWP_Holes";
            Require(get!=null && !String.IsNullOrWhiteSpace(config) && count>0,header,"缺少当前配置或实际孔位。");
            var h=Fields(get,header,4);
            bool hasEntry=h[0]=="9",hasHand=hasEntry || h[0]=="8",
                hasCounter=hasHand || h[0]=="7",hasShoulder=hasCounter || h[0]=="6",
                hasTaper=hasShoulder || h[0]=="5",hasSteps=hasTaper || h[0]=="4",
                hasSink=hasSteps || h[0]=="3",hasAngle=hasSink || h[0]=="2";
            Require((h[0]=="1" || hasAngle) && h[1]==config && h[2].Length>0 &&
                    h[3]==count.ToString(CultureInfo.InvariantCulture),header,"版本、配置、修订或实际孔数不符。");
            var records=Enumerable.Range(1,count).Select(i=>{
                var key="SWP_Hole_"+i.ToString(CultureInfo.InvariantCulture);
                var f=Fields(get,key,hasEntry?23:hasHand?22:hasCounter?21:hasShoulder?20:hasTaper?19:hasSteps?18:hasSink?17:hasAngle?15:14);
                double N(int j)=>Number(key,f[j]);
                bool back=f[4]=="back",through=f[5]=="through";
                double t=N(3),d=N(6),depth=N(7),threadDepth=N(11);
                double angle=hasAngle?N(14):0,outer=hasSink?N(15):0,included=hasSink?N(16):0;
                bool sink=outer!=0 || included!=0,stepped=hasSteps && f[17]!="-",taper=hasTaper && f[18]!="-";
                bool shoulder=hasShoulder && f[19]!="-",counter=hasCounter && f[20]!="-";
                bool shapedThrough=sink || stepped || taper || counter;
                Require((back || f[4]=="front") && (through || f[5]=="blind") &&
                        d>0 && depth>0 && (through?(!back || shapedThrough) && depth==t:depth<t),key,"加工面、贯穿状态、直径或深度不符。");
                Require(f[8]=="plain" || f[8]=="pin" || f[8]=="thread",key,"缺少明确的孔用途。");
                var use=f[8]=="thread"?HoleDesign.Use.Thread:f[8]=="pin"?HoleDesign.Use.Pin:HoleDesign.Use.Plain;
                // Only the hand field introduced in v8 may declare a left-hand thread.
                if(hasHand)Require(use==HoleDesign.Use.Thread?f[21]=="RH" || f[21]=="LH":f[21]=="-",
                    key,"螺纹孔旋向必须为 RH 或 LH，其他孔须填 -。");
                var entry=HoleDesign.Entry.None;
                if(hasEntry && f[22]!="-"){
                    Require(through && use==HoleDesign.Use.Thread &&
                        ((f[22]=="chamfer" && sink && !counter) || (f[22]=="protective" && counter && !sink)),
                        key,"通牙孔口须明确指定与锥面或圆柱沉孔匹配的用途，其他孔须填 -。");
                    entry=f[22]=="chamfer"?HoleDesign.Entry.Chamfer:HoleDesign.Entry.Protective;
                }
                Require(!through || use!=HoleDesign.Use.Thread || entry!=HoleDesign.Entry.None || threadDepth==t,
                    key,"直孔贯穿螺纹必须覆盖全厚。");
                var cut=new HoleProfile.Section(back?t-depth:0,back?t:depth,d,d);
                Require(!back || shapedThrough || (cut.Start>0 && cut.Start<t),key,"反面深度无法表示。");
                var sections=new[]{cut};
                double shoulderAngle=0;
                if(counter){
                    Require(through && (use==HoleDesign.Use.Plain || entry==HoleDesign.Entry.Protective) &&
                        !sink && !stepped && !taper && !shoulder && angle==0,key,
                        "圆柱沉孔须为普通贯穿孔或通牙保护沉孔，不可混填其他孔型。");
                    sections=Steps(key,f[20],t,d,back,true);
                }else if(shoulder){
                    Require(!through && use==HoleDesign.Use.Plain && !sink && !stepped && !taper,key,
                        "锥底台肩须为带钻尖的普通盲孔，不能混填沉头、阶梯孔或锥孔。");
                    sections=Shoulder(key,f[19],t,d,depth,angle,back,out shoulderAngle);
                }else if(taper){
                    Require(through && use==HoleDesign.Use.Plain && !sink && !stepped && angle==0,key,
                        "连续锥孔须为普通贯穿孔，不可混填钻尖、沉头或台肩。");
                    sections=new[]{Taper(key,f[18],t,d,back)};
                }else if(stepped){
                    Require(through && use==HoleDesign.Use.Plain && !sink && angle==0,key,
                        "多级阶梯孔须为普通通孔，钻尖及锥形沉头字段须为零。");
                    sections=Steps(key,f[17],t,d,back,false);
                }else if(sink){
                    Require(through && (use==HoleDesign.Use.Plain || entry==HoleDesign.Entry.Chamfer) && angle==0 &&
                            outer>d && included>0 && included<180,key,"锥形沉头或通牙倒角的大径、夹角、用途或钻尖字段不符。");
                    double height=(outer-d)/(2*Math.Tan(included*Math.PI/360));
                    double transition=back?t-height:height;
                    Require(transition>0 && transition<t,key,"沉头锥段或直壁深度不足。");
                    // Sections are always supplied in front-to-back order.
                    sections=back?new[]{new HoleProfile.Section(0,transition,d,d),
                                         new HoleProfile.Section(transition,t,d,outer)}
                                 :new[]{new HoleProfile.Section(0,transition,outer,d),
                                         new HoleProfile.Section(transition,t,d,d)};
                }else if(angle!=0){
                    Require(!through && angle>0 && angle<180,key,"钻尖仅适用于盲孔，夹角须在 0° 与 180° 之间。");
                    double apex=depth+d/(2*Math.Tan(angle*Math.PI/360));
                    Require(apex>depth && apex<t && (!back || t-apex<cut.Start),key,"钻尖余厚不足或深度无法表示。");
                    var tip=back?new HoleProfile.Section(t-apex,cut.Start,0,d)
                                :new HoleProfile.Section(depth,apex,d,0);
                    sections=new[]{cut,tip};
                }
                HoleProfile profile;
                try{profile=new HoleProfile(t,sections);}
                catch(InvalidDataException e){throw new InvalidDataException("H20 "+key+" 孔剖面无法解析。",e);}
                Require(!counter || (profile.Type==HoleProfile.Shape.Counterbore && profile.Through &&
                    profile.Rear==back),key,"圆柱沉孔加工面或孔型不符。");
                Require(!shoulder || (profile.Type==HoleProfile.Shape.ConicalShoulder && profile.Rear==back &&
                    Math.Abs(profile.ShoulderAngle-shoulderAngle)<1e-7 && Math.Abs(profile.TipAngle-angle)<1e-7),
                    key,"台肩夹角或钻尖角无法准确表示。");
                Require(!stepped || (profile.Type==HoleProfile.Shape.Stepped && profile.Through &&
                    profile.Rear==back),key,"多级阶梯孔加工面或孔型不符。");
                Require(!sink || (profile.Type==HoleProfile.Shape.Countersink && profile.Rear==back &&
                    Math.Abs(profile.EntryAngle-included)<1e-7),key,"沉头夹角无法准确表示。");
                var site=new HoleDesign.Site(f[0],N(1),N(2),profile);
                return new HoleDesign.Record(site,config,h[2],use,f[13],f[12],N(9),N(10),threadDepth,
                    leftHand:hasHand && f[21]=="LH",entryKind:entry);
            }).ToArray();
            HoleDesign.Group(records.Select(r=>r.Site).ToArray(),records,config,h[2]);
            return records;
        }
    }
}

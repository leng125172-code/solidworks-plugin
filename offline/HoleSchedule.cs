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
            Require(Regex.IsMatch(text,@"\A-?[0-9]+(?:\.[0-9]{1,6})?\z"),key,"尺寸需为毫米十进制数。");
            double result;
            Require(Double.TryParse(text,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,out result) && Point.Finite(result),key,"尺寸超出范围。");
            return result;
        }
        internal static HoleDesign.Record[] Read(Func<string,string> get,string config,int count){
            const string header="SWP_Holes";
            Require(get!=null && !String.IsNullOrWhiteSpace(config) && count>0,header,"缺少当前配置或实际孔位。");
            var h=Fields(get,header,4);
            Require(h[0]=="1" && h[1]==config && h[2].Length>0 &&
                    h[3]==count.ToString(CultureInfo.InvariantCulture),header,"版本、配置、修订或实际孔数不符。");
            var records=Enumerable.Range(1,count).Select(i=>{
                var key="SWP_Hole_"+i.ToString(CultureInfo.InvariantCulture);
                var f=Fields(get,key,14);
                double N(int j)=>Number(key,f[j]);
                bool back=f[4]=="back",through=f[5]=="through";
                double t=N(3),d=N(6),depth=N(7),threadDepth=N(11);
                Require((back || f[4]=="front") && (through || f[5]=="blind") &&
                        d>0 && depth>0 && (through?!back && depth==t:depth<t),key,"加工面、贯穿状态、直径或深度不符。");
                Require(f[8]=="plain" || f[8]=="pin" || f[8]=="thread",key,"缺少明确的孔用途。");
                var use=f[8]=="thread"?HoleDesign.Use.Thread:f[8]=="pin"?HoleDesign.Use.Pin:HoleDesign.Use.Plain;
                Require(!through || use!=HoleDesign.Use.Thread || threadDepth==t,key,"贯穿螺纹必须覆盖全厚。");
                var cut=new HoleProfile.Section(back?t-depth:0,back?t:depth,d,d);
                Require(!back || (cut.Start>0 && cut.Start<t),key,"反面深度无法表示。");
                var site=new HoleDesign.Site(f[0],N(1),N(2),new HoleProfile(t,new[]{cut}));
                return new HoleDesign.Record(site,config,h[2],use,f[13],f[12],N(9),N(10),threadDepth);
            }).ToArray();
            HoleDesign.Group(records.Select(r=>r.Site).ToArray(),records,config,h[2]);
            return records;
        }
    }
}

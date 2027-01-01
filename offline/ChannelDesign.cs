using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SWOffline.Layout {
    // 1|config|revision|source|plain-through|X+,x,y,z,d,length[|Y-,x,y,z,d,length]
    // Signs name entry face normals. Coordinates are absolute model mm, not sheet coordinates.
    internal static class ChannelDesign {
        static void Need(bool valid,string reason){
            if(!valid)throw new InvalidDataException("C46 "+reason);
        }
        static bool Identifier(string s)=>Regex.IsMatch(s,@"\A[\p{L}0-9][\p{L}0-9._-]*\z");
        static bool Matches(string token,double mm){
            return Regex.IsMatch(token,@"\A-?[0-9]+(?:\.[0-9]{1,6})?\z") &&
                double.TryParse(token,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,out var number) && Point.Finite(number) &&
                Math.Abs(number-mm)<=1e-6;
        }
        internal static string Verify(ChannelProfile profile,string config,string record)=>
            Verify(profile,config,record,out _);

        internal static string Verify(ChannelProfile profile,string config,string record,out ChannelProfile.Mouth[] entries){
            Need(profile!=null && profile.Channels.Length>=1 && profile.Channels.Length<=2 &&
                profile.Channels[0].Axis==0 && (profile.Channels.Length==1 || profile.Channels[1].Axis==1),
                "仅支持 X 向贯穿孔或 X、Y 向正交相交通道。");
            Need(!string.IsNullOrWhiteSpace(record) && !record.Any(char.IsControl),"缺少有效的通道设计依据。");
            var fields=record.Split('|');
            Need(fields.Length==5+profile.Channels.Length && fields[0]=="1","通道记录版本或孔数与模型不符。");
            Need(!string.IsNullOrWhiteSpace(config) && config.Trim()==config && fields[1]==config,
                "通道设计与引用配置不符。");
            Need(Identifier(fields[2]) && Identifier(fields[3]),"请提供通道设计修订和来源编号。");
            Need(fields[4]=="plain-through","请核对通道是否为无螺纹、无配合及无特殊公差的普通贯穿孔。");
            var summaries=new string[profile.Channels.Length];
            entries=new ChannelProfile.Mouth[profile.Channels.Length];
            for(int i=0;i<profile.Channels.Length;i++){
                var p=profile.Channels[i];
                var axis="XY"[p.Axis].ToString();
                var row=fields[5+i].Split(',');
                Need(row.Length==6 && (row[0]==axis+"+" || row[0]==axis+"-"),axis+" 向通道的入口面标识或字段数错误。");
                var mouth=row[0][1]=='+'?p.High:p.Low;
                for(int j=0;j<3;j++)
                    Need(Matches(row[j+1],mouth.Center[j]),row[0]+" 入口中心的 "+"XYZ"[j]+" 坐标与实体不符。");
                Need(Matches(row[4],p.Diameter) && Matches(row[5],p.Length),row[0]+" 孔径或贯穿长度与实体不符。");
                entries[i]=mouth;
                summaries[i]=$"{row[0]} 面进刀，入口中心 ({row[1]}, {row[2]}, {row[3]}) mm，Ø{row[4]} 贯穿 {row[5]} mm";
            }
            return $"配置 {config}，设计依据 {fields[3]}，修订 {fields[2]}。普通贯穿孔，无螺纹、配合或特殊公差。\r\n"+
                string.Join("\r\n",summaries);
        }
    }
}

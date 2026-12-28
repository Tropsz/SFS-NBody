using System;
using SFS.UI.ModGUI;
using TMPro;
using UnityEngine;
using static SFSNBody.Words;

namespace SFSNBody
{
    public sealed partial class FlightPanel
    {
        private bool editing;
        private readonly ForecastTime draft=new ForecastTime();
        private readonly Button[] columns=new Button[5];
        private RectTransform timePage,fieldLine;
        private Label summary;
        private static readonly string[] units={"Anos","Dias","Horas","Minutos","Segundos"};

        private void EditTime()
        {
            draft.Load(OrbitalMap.Length);
            visible=editing=true;
            planning=choosing=budgetEditing=false;
            syncAt=0;
        }

        private void SaveTime(int seconds)
        {
            Adjust(seconds);
            editing=false;
        }

        private void TimeKeyboard()
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            { SaveTime(draft.Seconds); return; }
            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.RightArrow)) draft.Select(draft.Active+1);
            else if (Input.GetKeyDown(KeyCode.LeftArrow)) draft.Select(draft.Active-1);
            else if (Input.GetKeyDown(KeyCode.Backspace)) draft.Backspace();
            else
            {
                string typed=Input.inputString;
                if (string.IsNullOrEmpty(typed)) return;
                foreach(char c in typed) if(c>='0' && c<='9') draft.Digit(c-'0');
            }
            syncAt=0;
        }

        private string PreviewTime()=>draft.Total>ForecastTime.Maximum ?
            T("Limite")+"   •   3650 d" : ForecastTime.Format(draft.Seconds);

        private void CreateTimeEditor(Transform root)
        {
            timePage=Group("Duration",root,Width,Height);
            Caption(timePage,20,92,760,54,"Duração",36,true,TextAlignmentOptions.Midline);
            Inset(timePage,154,226);
            for(int i=0;i<5;i++)
            {
                int n=i;
                int x=34+i*149;
                Caption(timePage,x,164,136,48,units[i],28,false,TextAlignmentOptions.Midline);
                columns[i]=Key(timePage,x,220,136,66,"",()=>draft.Select(n),36);
            }
            fieldLine=Group("Active field",timePage,96,4);
            var line=fieldLine.gameObject.AddComponent<UnityEngine.UI.Image>();
            line.raycastTarget=false;
            line.color=Readout;
            summary=Caption(timePage,34,302,732,58,"",36,true,TextAlignmentOptions.Midline);
            for(int i=0;i<9;i++)
            {
                int digit=i+1;
                Key(timePage,48+(i%3)*238,408+(i/3)*100,228,84,digit.ToString(),()=>draft.Digit(digit),40);
            }
            Key(timePage,48,708,228,84,"C",()=>draft.Load(0),36);
            Key(timePage,286,708,228,84,"0",()=>draft.Digit(0),40);
            Key(timePage,524,708,228,84,"",draft.Backspace,36,Symbol.Erase);
            Caption(timePage,20,814,760,56,T("Limite")+"   •   10 "+T("Anos")+"   /   3650 d",26,false,TextAlignmentOptions.Midline);
            Rule(timePage,888);
            Key(timePage,20,909,248,64,"Voltar",()=>editing=false);
            Key(timePage,276,909,248,64,"Auto",()=>SaveTime(0));
            Key(timePage,532,909,248,64,"OK",()=>SaveTime(draft.Seconds));
        }

        private void SyncTimeEditor()
        {
            for(int i=0;i<5;i++) columns[i].Text=draft[i].ToString();
            Place(fieldLine,54+draft.Active*149,292,96,4);
            summary.Text=PreviewTime();
        }

        private void FallbackEditor()
        {
            Text(new Rect(14,45,290,20),T("Duração")+"   •   "+T("Limite")+" 3650 d",Accent,12,true);
            for(int i=0;i<5;i++)
            {
                Text(new Rect(12+i*60,72,56,22),units[i],Color.white,13,false,true);
                if (Button(12+i*60,98,56,30,draft[i].ToString(),draft.Active==i)) draft.Select(i);
            }
            Text(new Rect(14,134,292,30),PreviewTime(),Color.white,14,false,true);
            for(int i=0;i<9;i++)
                if (Button(36+i%3*85,178+i/3*46,78,41,(i+1).ToString())) draft.Digit(i+1);
            if (Button(36,316,78,41,"C")) draft.Load(0);
            if (Button(121,316,78,41,"0")) draft.Digit(0);
            if (Button(206,316,78,41,"<-")) draft.Backspace();
            if (Button(14,391,93,32,"Voltar")) editing=false;
            if (Button(114,391,93,32,"Auto")) SaveTime(0);
            if (Button(214,391,93,32,"OK")) SaveTime(draft.Seconds);
        }
    }
}

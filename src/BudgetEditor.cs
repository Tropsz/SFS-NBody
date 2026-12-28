using System;
using System.Globalization;
using SFS.UI.ModGUI;
using UnityEngine;
using static SFSNBody.Words;

namespace SFSNBody
{
    internal sealed class SpeedInput
    {
        internal string Text {get;private set;}="";
        private bool replace;
        internal void Load(double value)
        {
            Text=value<0 ? "" : value.ToString("0.###",CultureInfo.InvariantCulture);
            replace=true;
        }

        internal void Key(char c)
        {
            if(c=='\b')
            {
                if(Text.Length!=0) Text=Text.Substring(0,Text.Length-1);
                replace=false;
                return;
            }
            if(c==',') c='.';
            if(c!='.' && (c<'0' || c>'9')) return;
            if(replace) { Text="";replace=false; }
            int dot=Text.IndexOf('.');
            if(c=='.')
            {
                if(dot<0) Text=(Text=="" ? "0" : Text)+".";
                return;
            }
            if((dot<0 && Text.Length>=9) || (dot>=0 && Text.Length-dot>3)) return;
            Text=(Text=="0" ? "" : Text)+c;
        }

        internal bool TryRead(out double value)=>double.TryParse(Text,NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,out value) && value>=0 && GravityField.Finite(value);
    }

    public sealed partial class FlightPanel
    {
        private readonly SpeedInput budgetInput=new SpeedInput();
        private bool budgetEditing;
        private RectTransform budgetPage;
        private Label budgetValue;
        private Button budgetButton;

        internal static string LimitText(double value)=>value.ToString("0.###")+" m/s";
        private string LimitCaption()=>customLimit<0 ? T("Personalizado") : "≤ "+LimitText(customLimit);

        private void EditBudget()
        {
            if(computation!=null) return;
            Disarm();
            budgetInput.Load(customLimit);
            budgetEditing=true;
            syncAt=0;
        }

        private void ClickOption(int i)
        {
            if(i==3 && (option==3 || options.Plans[3]==null)) EditBudget();
            else SelectOption(i);
        }

        private void SaveBudget(bool reset)
        {
            double limit=-1;
            if(!reset && !budgetInput.TryRead(out limit)) return;
            budgetEditing=false;
            syncAt=0;
            if(limit==customLimit) return;
            customLimit=limit;
            bool recalc=showPlan;
            DiscardResult();
            if(recalc) CalculateRoute();
        }

        private void BudgetKeyboard()
        {
            if(Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            { SaveBudget(false);return; }
            if(Input.GetKeyDown(KeyCode.Backspace)) budgetInput.Key('\b');
            else
            {
                string typed=Input.inputString;
                if(string.IsNullOrEmpty(typed)) return;
                foreach(char c in typed) budgetInput.Key(c);
            }
            syncAt=0;
        }

        private string InputCaption()=>(budgetInput.Text.Length==0 ? "—" :
            budgetInput.Text.Replace(".",CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator))+" m/s";

        private void CreateBudgetEditor(Transform root)
        {
            var p=budgetPage=Group("Cruise budget",root,Width,Height);
            Middle(p,105,58,"Personalizado",38,true);
            Inset(p,180,182);
            Middle(p,184,64,T("Limite")+" Δv   •   "+T("Após a partida"),30);
            budgetValue=Middle(p,251,84,"",55,true);
            for(int i=0;i<12;i++)
            {
                char c="123456789.0\b"[i];
                Key(p,48+i%3*238,395+i/3*100,228,84,c=='\b' ? "" : c.ToString(),
                    ()=>budgetInput.Key(c),40,c=='\b' ? Symbol.Erase : Symbol.None);
            }
            Rule(p,887);
            Key(p,20,909,248,64,"Voltar",()=>budgetEditing=false);
            Key(p,276,909,248,64,"Auto",()=>SaveBudget(true));
            Key(p,532,909,248,64,"OK",()=>SaveBudget(false));
        }

        private void FallbackBudget()
        {
            Text(new Rect(14,60,292,36),T("Limite")+" Δv   •   "+T("Após a partida"),Accent,15,true,true);
            Text(new Rect(14,107,292,42),InputCaption(),Aqua,21,true,true);
            for(int i=0;i<12;i++)
            {
                char c="123456789.0\b"[i];
                if(Button(36+i%3*85,178+i/3*46,78,41,c=='\b' ? "<-" : c.ToString())) budgetInput.Key(c);
            }
            if(Button(14,391,93,32,"Voltar")) budgetEditing=false;
            if(Button(114,391,93,32,"Auto")) SaveBudget(true);
            if(Button(214,391,93,32,"OK")) SaveBudget(false);
        }
    }
}

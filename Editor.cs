using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Plotter;

public partial class MainWindow
{
    readonly Dictionary<Curve,MathEditor> editors=[];
    MathEditor? activeEditor;
    bool fullscreen;
    WindowState previousState;

    void SetFullscreen(bool enabled)
    {
        if (fullscreen==enabled) return;
        if (enabled) previousState=WindowState;
        WindowState=WindowState.Normal;
        WindowStyle=enabled ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode=enabled ? ResizeMode.NoResize : ResizeMode.CanResize;
        WindowState=enabled ? WindowState.Maximized : previousState;
        MinButton.Visibility=CloseButton.Visibility=enabled ? Visibility.Visible : Visibility.Collapsed;
        ScreenButton.Content=enabled ? "\uE73F" : "\uE740";
        ScreenButton.ToolTip=enabled ? "Выйти из полноэкранного режима (Esc)" : "На весь экран (F11)";
        fullscreen=enabled;
    }
    void ToggleScreen(object sender,RoutedEventArgs e)=>SetFullscreen(!fullscreen);
    void Minimize(object sender,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    void CloseWindow(object sender,RoutedEventArgs e)=>Close();
    void WindowKey(object sender,KeyEventArgs e)
    {
        if (OwnedWindows.OfType<DerivativeRow.FormulaDialog>().FirstOrDefault() is {} dialog)
        {
            // An owner-directed shortcut must not change the graph behind a modal formula.
            dialog.HandleShortcut(e);
            e.Handled=true;
            return;
        }
        if (e.Key==Key.F11 || (fullscreen && e.Key==Key.Escape))
        {
            e.Handled=true;
            if (!e.IsRepeat) SetFullscreen(!fullscreen);
        }
        if (e.Key==Key.N && Keyboard.Modifiers==ModifierKeys.Control)
        {
            e.Handled=true;
            if (!e.IsRepeat) Add("");
        }
    }
    void ToggleKeys(object sender,RoutedEventArgs e)
    {
        bool hide=Keys.Visibility==Visibility.Visible;
        Keys.Visibility=hide ? Visibility.Collapsed : Visibility.Visible;
        KeyToggle.Content=hide ? "Показать клавиши" : "Скрыть клавиши";
    }

    void SetupKeys()
    {
        foreach (var (label,template) in new[]{
            ("x","x"),("x²","^2"),("xⁿ","^n"),("√","sqrt(#)"),("|x|","abs(#)"),("a/b","(#)/(1)"),
            ("sin","sin(#)"),("cos","cos(#)"),("tan","tan(#)"),("ln","ln(#)"),("log","log(#)"),("eˣ","exp(#)"),
            ("π","π"),("e","e"),("( )","(#)"),("×","·"),("÷","/"),("−","−") })
        {
            var key=new Button {Content=label,Focusable=false,Margin=new Thickness(2),Padding=new Thickness(1,4,1,4),
                FontSize=16,FontFamily=new("Cambria Math"),ToolTip=template.Replace("#","x")};
            key.Click+=(_,_)=>{
                if (activeEditor==null || !editors.ContainsValue(activeEditor))
                {
                    if (editors.Count==0) Add("");
                    activeEditor=editors.Values.Last();
                }
                activeEditor.Focus();
                Insert(activeEditor,template);
                activeEditor.BringIntoView();
            };
            Keys.Children.Add(key);
        }
    }

    static void Insert(TextBox box,string template)
    {
        if (box is MathEditor math && template is "/" or "(#)/(1)" or "^n" or "sqrt(#)")
        {
            math.Structure(template switch { "^n"=>"^","sqrt(#)"=>"√",_=>"/" });
            return;
        }
        int start=box.SelectionStart;
        string selected=box.SelectedText, text=template;
        int offset=-1, length=0;
        if (template.Contains('#'))
        {
            text=template.Replace("#",selected.Length>0 ? selected : "x");
            if (selected.Length==0) { offset=template.IndexOf('#'); length=1; }
            else if (template=="(#)/(1)") { offset=text.Length-2; length=1; }
        }
        else if (template.StartsWith('^'))
        {
            bool needsBase=start==0 || "+-−*/·^=(".Contains(box.Text[start-1]);
            string basis=selected.Length>0 ? "("+selected+")" : needsBase ? "x" : "";
            text=basis+(template=="^n" ? "^(2)" : "²");
            if (template=="^n") { offset=text.Length-2; length=1; }
        }
        else if (template=="(")
        {
            text="("+selected+")";
            if (selected.Length==0) offset=1;
        }
        else if (template is "x" or "e" or "π" && start>0 && char.IsLetter(box.Text[start-1]))
            text="·"+template;
        if (box.Text.Length-selected.Length+text.Length>box.MaxLength) return;
        box.SelectedText=text;
        box.Select(start+(offset<0 ? text.Length : offset),length);
    }

    void BindEditor(Curve curve,MathEditor box)
    {
        editors.Add(curve,box);
        box.PreviewTextInput+=(_,e)=>{
            if (e.Handled) return;
            if (e.Text=="(")
            {
                Insert(box,"(");
                e.Handled=true;
            }
            else if (e.Text==")" && box.SelectionLength==0 && box.CaretIndex<box.Text.Length &&
                     box.Text[box.CaretIndex]==')')
            {
                box.CaretIndex++;
                e.Handled=true;
            }
        };
        box.PreviewKeyDown+=(_,e)=>{
            if (e.Handled) return;
            int i=box.CaretIndex;
            if (e.Key==Key.Back && box.SelectionLength==0 && i>0 && i<box.Text.Length &&
                box.Text[i-1]=='(' && box.Text[i]==')')
            {
                box.Select(i-1,2);
                box.SelectedText="";
                e.Handled=true;
            }
            if (e.Key!=Key.Enter) return;
            e.Handled=true;
            if (e.IsRepeat || curve.Eval==null) return;
            int next=Plot.Curves.IndexOf(curve)+1;
            if (next==Plot.Curves.Count) Add("");
            else
            {
                var target=editors[Plot.Curves[next]];
                target.Focus();
                target.SelectAll();
                target.BringIntoView();
            }
        };
    }
}

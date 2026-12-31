using System;
using System.IO;

internal static class PhaseDriver {
    static void Case(string name,Action<string> run){
        SyntheticPhase.Assert(!Directory.Exists(name),"existing "+name);
        run(Directory.CreateDirectory(name).FullName);
        Console.WriteLine("PASS "+name);
    }
    public static int Main(){
        SyntheticPhase.Assert(File.Exists(".owner") && Path.GetFileName(Environment.CurrentDirectory)==
            "Octo56-audit-"+File.ReadAllText(".owner"),"synthetic fixtures only");
        Case("PhaseRecovery",PhaseRecovery.Run);
        Case("PhaseQuota",PhaseQuota.Run);
        Case("PhaseContent",PhaseContent.Run);
        Case("PhaseHistory",PhaseHistory.Run);
        Case("PhaseStorage",PhaseStorage.Run);
        return 0;
    }
}

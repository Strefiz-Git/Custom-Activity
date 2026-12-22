A=/usr/lib/mono/4.8-api
mcs -codepage:utf8 -langversion:5 -target:winexe -win32icon:app.ico -out:Presenca.exe -nostdlib -r:$A/mscorlib.dll -r:$A/System.dll -r:$A/System.Core.dll -r:$A/System.Windows.Forms.dll -r:$A/System.Drawing.dll -r:$A/System.Web.Extensions.dll -r:$A/System.Net.Http.dll Core.cs App.cs

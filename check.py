from openpyxl import load_workbook
from datetime import timedelta
from zipfile import ZipFile
for filename, totals in [('boundary.xlsx',[5.5,11.5,41.5]),('empty.xlsx',[0,0,0]),('sample.xlsx',[3.5]*3)]:
    assert ZipFile(filename).testzip() is None
    w=load_workbook(filename,data_only=True)
    f=load_workbook(filename)
    assert w.sheetnames==['Daily','Weekly','Monthly','Entries']
    lines=list(w['Entries'].values)[4:]
    for tab, expected in zip(w.sheetnames,totals):
        s=w[tab]
        subset=[r for r in lines if s['B3'].value<=r[0]<=s['D3'].value]
        assert abs(sum(x[5] for x in subset)-expected)<1e-9
        assert s.cell(s.max_row,5).value==expected
        assert s.cell(s.max_row,6).value==timedelta(hours=expected)
        assert s.cell(s.max_row,4).value==len(subset)
        for row in range(5,s.max_row):
            project=[x for x in subset if x[1]==s.cell(row,1).value]
            assert len(project)==s.cell(row,4).value
            assert abs(sum(x[5] for x in project)-s.cell(row,5).value)<1e-9
            assert f[tab].cell(row,5).value.startswith('=SUMIFS(')
        print(filename,tab,expected,'OK')
    assert all(c.data_type!='f' for row in f['Entries'] for c in row)

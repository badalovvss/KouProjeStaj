INSERT staj.TatilYillari VALUES(2025),(2026),(2027);
INSERT staj.Tatiller(Tarih,Ad,Pay)
SELECT DATEFROMPARTS(y.Yil,g.Ay,g.Gun),g.Ad,g.Pay FROM staj.TatilYillari y CROSS JOIN (VALUES
    (1,1,N'Yılbaşı',1.0),(4,23,N'Ulusal Egemenlik ve Çocuk Bayramı',1.0),(5,1,N'Emek ve Dayanışma Günü',1.0),
    (5,19,N'Atatürk’ü Anma, Gençlik ve Spor Bayramı',1.0),(7,15,N'Demokrasi ve Millî Birlik Günü',1.0),
    (8,30,N'Zafer Bayramı',1.0),(10,28,N'Cumhuriyet Bayramı arifesi',0.5),(10,29,N'Cumhuriyet Bayramı',1.0)
) g(Ay,Gun,Ad,Pay);
INSERT staj.Tatiller(Tarih,Ad,Pay)
SELECT DATEADD(day,i.N,b.Arefe),b.Ad+CASE WHEN i.N=0 THEN N' arifesi' ELSE N'' END,CASE WHEN i.N=0 THEN 0.5 ELSE 1.0 END
FROM (VALUES(CONVERT(date,'20250329'),N'Ramazan Bayramı',3),('20250605',N'Kurban Bayramı',4),('20260319',N'Ramazan Bayramı',3),
     ('20260526',N'Kurban Bayramı',4),('20270308',N'Ramazan Bayramı',3),('20270515',N'Kurban Bayramı',4)) b(Arefe,Ad,Gun)
CROSS JOIN (VALUES(0),(1),(2),(3),(4)) i(N)
WHERE i.N<=b.Gun AND NOT EXISTS(SELECT 1 FROM staj.Tatiller t WHERE t.Tarih=DATEADD(day,i.N,b.Arefe));
-- Kurumun kesin yarıyıl tarihleri açıklanınca bu örnek sınırlar güncellenir.
INSERT staj.Donemler(Yil,Donem,IlkGun,SonGun)
SELECT y.Yil,d.Ad,DATEFROMPARTS(y.Yil+d.F1,d.A1,1),EOMONTH(DATEFROMPARTS(y.Yil+d.F2,d.A2,1))
FROM (VALUES(2024),(2025),(2026),(2027)) y(Yil)
CROSS JOIN (VALUES(N'Güz',0,9,1,1),(N'Bahar',1,2,1,6),(N'Yaz',1,7,1,8)) d(Ad,F1,A1,F2,A2);
GO
CREATE OR ALTER FUNCTION staj.StajGunleri(@ilk date,@son date,@maske tinyint)
RETURNS TABLE AS RETURN (
    WITH rakam AS (SELECT n FROM (VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) t(n)),
    sayi AS (SELECT a.n+10*b.n+100*c.n n FROM rakam a CROSS JOIN rakam b CROSS JOIN rakam c),
    gun AS (SELECT DATEADD(day,n,@ilk) Tarih FROM sayi WHERE n<=DATEDIFF(day,@ilk,@son) AND n<366)
    SELECT g.Tarih,CONVERT(decimal(2,1),1.0-ISNULL(t.Pay,0.0)) GunPayi,t.Ad AS Tatil
    FROM gun g LEFT JOIN staj.Tatiller t ON t.Tarih=g.Tarih
    WHERE (@maske & CONVERT(int,POWER(2,((DATEDIFF(day,CONVERT(date,'19000101'),g.Tarih)%7)+7)%7)))<>0
);
GO

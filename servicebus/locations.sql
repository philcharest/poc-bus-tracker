IF DB_ID(N'BusTracker') IS NULL CREATE DATABASE BusTracker;
GO
USE BusTracker;
GO
IF OBJECT_ID(N'dbo.Locations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Locations (
        Id bigint IDENTITY PRIMARY KEY,
        BusId nvarchar(64) NOT NULL,
        Latitude float NOT NULL,
        Longitude float NOT NULL,
        Accuracy float NULL,
        Altitude float NULL,
        Velocity float NULL,
        Battery int NULL,
        Timestamp bigint NOT NULL,
        Course float NULL,
        Published bit NOT NULL
    );
    CREATE INDEX IX_Locations_Timestamp ON dbo.Locations (Timestamp);
    CREATE UNIQUE INDEX IX_Locations_Dedup ON dbo.Locations (BusId, Timestamp, Latitude, Longitude);
    CREATE INDEX IX_Locations_Published ON dbo.Locations (Published, Id);
END;
GO

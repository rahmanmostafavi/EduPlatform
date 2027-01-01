/*
  CourseOffer optimistic concurrency.
  SQL Server generates a new rowversion on every update; EF Core includes the
  originally-read value in UPDATE predicates and reports stale writes as a
  concurrency exception.
*/
IF COL_LENGTH(N'commerce.CourseOffers', N'RowVersion') IS NULL
BEGIN
    ALTER TABLE [commerce].[CourseOffers]
        ADD [RowVersion] rowversion NOT NULL;
END;

CREATE DATABASE RPMP_DB;
GO

USE RPMP_DB;
GO

CREATE TABLE Users (
    UserId          INT IDENTITY(1,1) PRIMARY KEY,
    Name            NVARCHAR(100)   NOT NULL,
    Email           NVARCHAR(150)   NOT NULL UNIQUE,
    PasswordHash    NVARCHAR(256)   NOT NULL,
    Role            NVARCHAR(20)    NOT NULL
                        CONSTRAINT CK_Users_Role
                        CHECK (Role IN ('Student', 'Faculty', 'Admin')),
    CreatedDate     DATETIME        NOT NULL DEFAULT GETDATE()
);
GO

CREATE TABLE Categories (
    CategoryId      INT IDENTITY(1,1) PRIMARY KEY,
    CategoryName    NVARCHAR(100)   NOT NULL UNIQUE
);
GO

CREATE TABLE ResearchPapers (
    PaperId         INT IDENTITY(1,1) PRIMARY KEY,
    Title           NVARCHAR(250)   NOT NULL,
    Abstract        NVARCHAR(MAX)   NOT NULL,
    AuthorId        INT             NOT NULL,
    CategoryId      INT             NOT NULL,
    FilePath        NVARCHAR(300)   NOT NULL,
    UploadDate      DATETIME        NOT NULL DEFAULT GETDATE(),
    Status          NVARCHAR(20)    NOT NULL DEFAULT 'Pending'
                        CONSTRAINT CK_Papers_Status
                        CHECK (Status IN ('Pending', 'Approved', 'Rejected')),
    ReviewedBy      INT             NULL,
    ReviewDate      DATETIME        NULL,
    Remarks         NVARCHAR(500)   NULL,

    CONSTRAINT FK_Papers_Author
        FOREIGN KEY (AuthorId) REFERENCES Users(UserId),

    CONSTRAINT FK_Papers_Category
        FOREIGN KEY (CategoryId) REFERENCES Categories(CategoryId),

    CONSTRAINT FK_Papers_Reviewer
        FOREIGN KEY (ReviewedBy) REFERENCES Users(UserId)
);
GO

CREATE INDEX IX_Papers_Status   ON ResearchPapers(Status);
CREATE INDEX IX_Papers_Category ON ResearchPapers(CategoryId);
CREATE INDEX IX_Papers_Author   ON ResearchPapers(AuthorId);
GO

INSERT INTO Categories (CategoryName) VALUES
    ('Computer Science'),
    ('Electronics'),
    ('Mechanical Engineering'),
    ('Data Science'),
    ('Civil Engineering');
GO
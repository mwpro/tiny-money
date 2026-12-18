-- latin2 cannot store characters such as € or emoji (e.g. Revolut notifications: "Zapłacono 99,48 zł (22,14 €)").
-- No explicit collation: tables get the server's default utf8mb4 collation, the same as the tables
-- created in M004/M005, so cross-table string comparisons do not hit "Illegal mix of collations".
ALTER TABLE category CONVERT TO CHARACTER SET utf8mb4;
ALTER TABLE subcategory CONVERT TO CHARACTER SET utf8mb4;
ALTER TABLE budget CONVERT TO CHARACTER SET utf8mb4;
ALTER TABLE tag CONVERT TO CHARACTER SET utf8mb4;
ALTER TABLE vendor CONVERT TO CHARACTER SET utf8mb4;
ALTER TABLE vendor_alias CONVERT TO CHARACTER SET utf8mb4;
ALTER TABLE `transaction` CONVERT TO CHARACTER SET utf8mb4;
ALTER TABLE transaction_tag CONVERT TO CHARACTER SET utf8mb4;
ALTER TABLE plan CONVERT TO CHARACTER SET utf8mb4;
ALTER TABLE plan_tag CONVERT TO CHARACTER SET utf8mb4;

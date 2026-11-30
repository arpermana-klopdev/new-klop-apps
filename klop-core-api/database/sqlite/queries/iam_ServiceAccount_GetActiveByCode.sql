SELECT ServiceAccountId
FROM iam_ServiceAccounts
WHERE AccountCode = @AccountCode
  AND StatusCode = 'Active';

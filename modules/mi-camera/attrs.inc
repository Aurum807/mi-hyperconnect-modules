M GetItem(REFGUID guidKey, PROPVARIANT *pValue) override{return store->GetItem(guidKey,pValue);}
M GetItemType(REFGUID guidKey, MF_ATTRIBUTE_TYPE *pType) override{return store->GetItemType(guidKey,pType);}
M CompareItem(REFGUID guidKey, REFPROPVARIANT Value, BOOL *pbResult) override{return store->CompareItem(guidKey,Value,pbResult);}
M Compare(IMFAttributes *pTheirs, MF_ATTRIBUTES_MATCH_TYPE MatchType, BOOL *pbResult) override{return store->Compare(pTheirs,MatchType,pbResult);}
M GetUINT32(REFGUID guidKey, UINT32 *punValue) override{return store->GetUINT32(guidKey,punValue);}
M GetUINT64(REFGUID guidKey, UINT64 *punValue) override{return store->GetUINT64(guidKey,punValue);}
M GetDouble(REFGUID guidKey, double *pfValue) override{return store->GetDouble(guidKey,pfValue);}
M GetGUID(REFGUID guidKey, GUID *pguidValue) override{return store->GetGUID(guidKey,pguidValue);}
M GetStringLength(REFGUID guidKey, UINT32 *pcchLength) override{return store->GetStringLength(guidKey,pcchLength);}
M GetString(REFGUID guidKey, LPWSTR pwszValue, UINT32 cchBufSize, UINT32 *pcchLength) override{return store->GetString(guidKey,pwszValue,cchBufSize,pcchLength);}
M GetAllocatedString(REFGUID guidKey, LPWSTR *ppwszValue, UINT32 *pcchLength) override{return store->GetAllocatedString(guidKey,ppwszValue,pcchLength);}
M GetBlobSize(REFGUID guidKey, UINT32 *pcbBlobSize) override{return store->GetBlobSize(guidKey,pcbBlobSize);}
M GetBlob(REFGUID guidKey, UINT8 *pBuf, UINT32 cbBufSize, UINT32 *pcbBlobSize) override{return store->GetBlob(guidKey,pBuf,cbBufSize,pcbBlobSize);}
M GetAllocatedBlob(REFGUID guidKey, UINT8 **ppBuf, UINT32 *pcbSize) override{return store->GetAllocatedBlob(guidKey,ppBuf,pcbSize);}
M GetUnknown(REFGUID guidKey, REFIID riid, LPVOID *ppv) override{return store->GetUnknown(guidKey,riid,ppv);}
M SetItem(REFGUID guidKey, REFPROPVARIANT Value) override{return store->SetItem(guidKey,Value);}
M DeleteItem(REFGUID guidKey) override{return store->DeleteItem(guidKey);}
M DeleteAllItems() override{return store->DeleteAllItems();}
M SetUINT32(REFGUID guidKey, UINT32 unValue) override{return store->SetUINT32(guidKey,unValue);}
M SetUINT64(REFGUID guidKey, UINT64 unValue) override{return store->SetUINT64(guidKey,unValue);}
M SetDouble(REFGUID guidKey, double fValue) override{return store->SetDouble(guidKey,fValue);}
M SetGUID(REFGUID guidKey, REFGUID guidValue) override{return store->SetGUID(guidKey,guidValue);}
M SetString(REFGUID guidKey, LPCWSTR wszValue) override{return store->SetString(guidKey,wszValue);}
M SetBlob(REFGUID guidKey, const UINT8 *pBuf, UINT32 cbBufSize) override{return store->SetBlob(guidKey,pBuf,cbBufSize);}
M SetUnknown(REFGUID guidKey, IUnknown *pUnknown) override{return store->SetUnknown(guidKey,pUnknown);}
M LockStore() override{return store->LockStore();}
M UnlockStore() override{return store->UnlockStore();}
M GetCount(UINT32 *pcItems) override{return store->GetCount(pcItems);}
M GetItemByIndex(UINT32 unIndex, GUID *pguidKey, PROPVARIANT *pValue) override{return store->GetItemByIndex(unIndex,pguidKey,pValue);}
M CopyAllItems(IMFAttributes *pDest) override{return store->CopyAllItems(pDest);}

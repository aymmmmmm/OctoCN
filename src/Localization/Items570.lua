-- Apply only full ID + English + previous Chinese matches in the private
-- in-memory dictionaries. Links, loot, item tooltips, and suffixes share them.
do
    local function replace(pool,index,old,new)
        local s=pool[index]
        if not s then return end
        local i,j=s:find(old,1,true)
        if i and not s:find(old,j+1,true) then
            pool[index]=s:sub(1,i-1)..new..s:sub(j+1)
        end
    end
    local function sized(text) return #text..":"..text end
    local function item(id,en,previous,zh)
        local prefix="\001"..(id%32).."\002"..en.."\002"
        replace(cn52data.item,math.floor(id/32),prefix..previous.."\001",prefix..zh.."\001")
        local set=cn52setIndex[id]
        if set then
            -- Set members use byte-length prefixes, not the item delimiters.
            replace(cn52sets,set,sized(en)..sized(previous),sized(en)..sized(zh))
        end
    end
    -- REVIEWED_ITEM_NAMES

    -- Keep the quest tracker's reverse lookup consistent with the title by ID.
    local function title(id,old)
        local pair=cn570Quests.title[id]
        local key="\001"..(id%32).."\002"..pair[1].."\002"
        replace(cn52data.title,math.floor(id/32),key..old.."\001",key..pair[2].."\001")
    end
    title(41813,"巴洛自有月光照")
    title(42006,"寻找伊文派克")

    -- Same ID can have a separate valid alias (Mailbox / Horde Mailbox).
    -- Add only the missing full key. Do not overwrite any existing pair.
    local function alias(pool,id,en,zh)
        local index=math.floor(id/32)
        local s=pool[index] or "\001"
        local entry="\001"..(id%32).."\002"..en.."\002"
        if not s:find(entry,1,true) and s:sub(-1)=="\001" then
            pool[index]=s:sub(1,-2)..entry..zh.."\001"
        end
    end
    -- The object tooltip returns before cn556Line.
    for id,pair in pairs(cn560Pairs.object) do
        alias(cn52data.object,id,pair[1],pair[2])
    end
    local function apostrophe(id,en)
        local ascii=en:gsub("’","'")
        local zh=cn52exact("item",id,ascii)
        if zh~=ascii then alias(cn52data.item,id,en,zh) end
    end
    apostrophe(55064,"Ol’ Biggin’s Substitute Broom")
    apostrophe(55065,"Smudge’s Necklace of Good Fortune")
    apostrophe(55066,"Master Kang’s Inner Focus")
    apostrophe(55067,"Simone’s Dainty Boquet of Begonias")
    apostrophe(92046,"Medivh’s Ghostly Dust")
end
